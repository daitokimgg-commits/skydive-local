using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Storage.Streams;

namespace Skydive;

internal sealed record WirelessItem(string Key,string Name,bool Connected,int? Charge,bool LowEnergy=false)
{
    internal string Icon=>Regex.IsMatch(Name,"mouse|мыш|mx master|g502|g pro",RegexOptions.IgnoreCase)?"\uE962":
        Regex.IsMatch(Name,"клав|keyboard|keys|keychron",RegexOptions.IgnoreCase)?"\uE765":
        Regex.IsMatch(Name,"head|buds|pods|науш|гарнит|ear|tws|wh-|freeclip|cloud",RegexOptions.IgnoreCase)?"\uE7F6":
        Regex.IsMatch(Name,"phone|honor|iphone|galaxy s|pixel |xiaomi",RegexOptions.IgnoreCase)?"\uE8EA":
        Regex.IsMatch(Name,"controller|gamepad|xbox|dualsense",RegexOptions.IgnoreCase)?"\uE7FC":"\uE702";
    internal string Detail=>!Connected?"Не подключено":Charge is int percent?percent+"%":"Заряд недоступен";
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
            return best with{Charge=best.Connected?group.Where(x=>x.Connected).Select(x=>Percent(x.Charge)).FirstOrDefault(n=>n.HasValue):null};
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
        var nodes=Find("",DeviceInformationKind.Device,ct);
        var byContainer=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
        foreach(var node in await nodes)
            if(Percent(Property(node,Battery)) is int p&&ContainerOf(node) is {Length:>0} key)byContainer[key]=p;
        var found=new List<WirelessItem>();
        foreach(var pair in new[]{(list:await classic,le:false),(list:await low,le:true)}){
            foreach(var info in pair.list){
                cancel.ThrowIfCancellationRequested();
                bool connected=Property(info,Connected) is true;
                string container=ContainerOf(info);
                string deviceKey=container.Length>0?container:Property(info,Address)?.ToString()??info.Id;
                int? percent=Percent(Property(info,Battery));
                if(!percent.HasValue&&byContainer.TryGetValue(container,out int known))percent=known;
                if(live&&pair.le&&connected&&percent==null&&!ct.IsCancellationRequested)
                {
                    using var read=CancellationTokenSource.CreateLinkedTokenSource(ct);
                    read.CancelAfter(1700);
                    percent=await GattCharge(info.Id,read.Token);
                }
                found.Add(new(deviceKey,info.Name.Trim(),connected,percent,pair.le));
            }
        }
        return Merge(found);
    }
}
