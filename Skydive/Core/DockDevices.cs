using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Storage.Streams;

namespace Skydive;

internal sealed record WirelessItem(string Key,string Name,bool Connected,int? Charge,bool LowEnergy=false,string Link="Bluetooth",int? Previous=null)
{
    internal string Icon=>Regex.IsMatch(Name,"mouse|мыш|mx master|g502|g pro",RegexOptions.IgnoreCase)?"\uE962":
        Regex.IsMatch(Name,"клав|keyboard|keys|keychron",RegexOptions.IgnoreCase)?"\uE765":
        Regex.IsMatch(Name,"head|buds|pods|науш|гарнит|ear|tws|wh-|freeclip|cloud",RegexOptions.IgnoreCase)?"\uE7F6":
        Regex.IsMatch(Name,"phone|honor|iphone|galaxy s|pixel |xiaomi",RegexOptions.IgnoreCase)?"\uE8EA":
        Regex.IsMatch(Name,"controller|gamepad|xbox|dualsense",RegexOptions.IgnoreCase)?"\uE7FC":"\uE702";
    internal string Detail=>!Connected?Previous is {} old?"Отключено · было "+old+"%":"Не подключено":Link!="Bluetooth"?Link+(Charge is {} n?"  ·  "+n+"%":"  ·  заряд недоступен"):
        Charge is int percent?percent+"%":"Заряд недоступен";
}

internal static class DockDevices
{
    // Windows exposes the battery on a child devnode for many HID and audio devices.
    const string Battery="{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2";
    const string Container="System.Devices.ContainerId";
    const string Endpoint="System.Devices.Aep.ContainerId";
    const string Connected="System.Devices.Aep.IsConnected";
    const string Address="System.Devices.Aep.DeviceAddress";
    static readonly string[] Fields=[Connected,Endpoint,Container,Address,Battery];
    internal static int? Percent(object? data)=>data switch{
        byte n when n<=100=>n,ushort n when n<=100=>n,uint n when n<=100=>(int)n,
        int n when n is >=0 and <=100=>n,short n when n is >=0 and <=100=>n,_=>null
    };
    static object? Property(DeviceInformation info,string key)=>info.Properties.TryGetValue(key,out var v)?v:null;
    static string ContainerOf(DeviceInformation info)
    {
        foreach(string name in new[]{Endpoint,Container})
            if(Guid.TryParse(Property(info,name)?.ToString(),out var id)&&id!=Guid.Empty)return id.ToString("N");
        return "";
    }
    internal static WirelessItem[] Merge(IEnumerable<WirelessItem> items)=>items
        .Where(d=>!string.IsNullOrWhiteSpace(d.Name)&&!string.IsNullOrWhiteSpace(d.Key))
        .GroupBy(d=>d.Key,StringComparer.OrdinalIgnoreCase)
        .Select(group=>{
            var best=group.OrderByDescending(x=>x.Connected).ThenByDescending(x=>x.Charge!=null).First();
            return best with{Previous=best.Connected?null:group.Select(x=>Percent(x.Charge)).FirstOrDefault(n=>n.HasValue),Charge=best.Connected?group.Where(x=>x.Connected).Select(x=>Percent(x.Charge)).FirstOrDefault(n=>n.HasValue):null};
        }).OrderByDescending(x=>x.Connected).ThenBy(x=>x.Name,StringComparer.CurrentCultureIgnoreCase).ToArray();

    static async Task<DeviceInformation[]> Find(string selector,DeviceInformationKind kind,CancellationToken cancel)
    {
        try{
            var results=await DeviceInformation.FindAllAsync(selector,Fields,kind).AsTask(cancel);
            return results.ToArray();
        }catch(OperationCanceledException){return [];}
        catch(Exception ex){Paths.Log("bluetooth-enum",ex);return [];}
    }

    static async Task<int?> GattCharge(string id,CancellationToken cancel)
    {
        try{
            // Read only already-connected, paired peripherals. No scan or pairing request.
            using var le=await BluetoothLEDevice.FromIdAsync(id).AsTask(cancel);
            if(le==null||le.ConnectionStatus!=BluetoothConnectionStatus.Connected||!le.DeviceInformation.Pairing.IsPaired)return null;
            var services=await le.GetGattServicesForUuidAsync(GattServiceUuids.Battery,BluetoothCacheMode.Cached).AsTask(cancel);
            if(services.Status!=GattCommunicationStatus.Success)return null;
            try{
                foreach(var service in services.Services){
                    var chars=await service.GetCharacteristicsForUuidAsync(GattCharacteristicUuids.BatteryLevel,BluetoothCacheMode.Cached).AsTask(cancel);
                    if(chars.Status!=GattCommunicationStatus.Success)continue;
                    foreach(var ch in chars.Characteristics){
                        if(!ch.CharacteristicProperties.HasFlag(GattCharacteristicProperties.Read))continue;
                        var result=await ch.ReadValueAsync(BluetoothCacheMode.Uncached).AsTask(cancel);
                        if(result.Status!=GattCommunicationStatus.Success||result.Value.Length!=1)continue;
                        using var data=DataReader.FromBuffer(result.Value);
                        if(Percent(data.ReadByte()) is int value)return value;
                    }
                }
            }finally{foreach(var service in services.Services)service.Dispose();}
        }catch(OperationCanceledException){}
        catch(Exception ex){Paths.Log("bluetooth-battery",ex);}
        return null;
    }

    internal static async Task<WirelessItem[]> Read(CancellationToken cancel,bool live=true)
    {
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(TimeSpan.FromSeconds(7));
        var ct=limit.Token;
        var classic=Find(BluetoothDevice.GetDeviceSelectorFromPairingState(true),DeviceInformationKind.AssociationEndpoint,ct);
        var low=Find(BluetoothLEDevice.GetDeviceSelectorFromPairingState(true),DeviceInformationKind.AssociationEndpoint,ct);
        var active=Find(BluetoothDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected),DeviceInformationKind.AssociationEndpoint,ct);
        var activeLe=Find(BluetoothLEDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected),DeviceInformationKind.AssociationEndpoint,ct);
        var native=Task.Run(DeviceInventory.Classic,cancel);
        var parts=DeviceInventory.Parts(cancel);
        var byAddress=parts.Where(p=>p.Address!="").GroupBy(p=>p.Address).ToDictionary(g=>g.Key,g=>g.First().Group);
        var battery=parts.Where(p=>p.Level!=null).GroupBy(p=>p.Group).ToDictionary(g=>g.Key,g=>g.First().Level);
        var found=new List<WirelessItem>();
        foreach(var part in parts.Where(p=>p.Address!=""&&p.Name!=""))
            found.Add(new(part.Group,part.Name,false,null));
        foreach(var d in await native){
            string key=byAddress.GetValueOrDefault(d.Key,d.Key);
            found.Add(d with{Key=key,Charge=battery.GetValueOrDefault(key)});
        }
        foreach(var pair in new[]{(list:await activeLe,le:true,on:true),(list:await active,le:false,on:true),
                                    (list:await low,le:true,on:false),(list:await classic,le:false,on:false)}){
            foreach(var info in pair.list){
                cancel.ThrowIfCancellationRequested();
                bool connected=pair.on||Property(info,Connected) is true;
                string container=ContainerOf(info);
                string address=Regex.Replace(Property(info,Address)?.ToString()??"","[^0-9A-Fa-f]","").ToUpperInvariant();
                string key=byAddress.GetValueOrDefault(address,container.Length>0?container:address.Length>0?address:info.Id);
                int? percent=Percent(Property(info,Battery))??battery.GetValueOrDefault(key);
                if(live&&pair.le&&connected&&percent==null&&!ct.IsCancellationRequested&&!found.Any(x=>x.Key==key&&x.Charge!=null)){
                    using var read=CancellationTokenSource.CreateLinkedTokenSource(ct);
                    read.CancelAfter(1400);
                    percent=await GattCharge(info.Id,read.Token);
                }
                found.Add(new(key,info.Name.Trim(),connected,percent,pair.le));
            }
        }
        return Merge(found.Concat(DeviceInventory.Receivers(parts)));
    }
}
