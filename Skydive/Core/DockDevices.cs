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
        int n when n is >=0 and <=100=>n,short n when n is >=0 and <=100=>n,
        long n when n is >=0 and <=100=>(int)n,
        string text when byte.TryParse(text.Trim().TrimEnd('%'),out var value)&&value<=100=>value,_=>null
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

    internal static string RadioAddress(string? text,string id)
    {
        var address=Regex.Replace(text??"","[^0-9A-Fa-f]","").ToUpperInvariant();
        if(address.Length==12)return address;
        var match=Regex.Match(id,@"([0-9a-f]{2}(?:[:-][0-9a-f]{2}){5})$",RegexOptions.IgnoreCase);
        return match.Success?match.Value.Replace(":","").Replace("-","").ToUpperInvariant():"";
    }
    static async Task<Dictionary<string,int>> ReadPower(CancellationToken ct){
        var levels=new Dictionary<string,int>();
        try{
            var devices=await DeviceInformation.FindAllAsync(Windows.Devices.Power.Battery.GetDeviceSelector(),
                new[]{Container},DeviceInformationKind.DeviceInterface).AsTask(ct);
            foreach(var device in devices){
                var id=ContainerOf(device);
                if(id.Length==0)continue;
                var source=await Windows.Devices.Power.Battery.FromIdAsync(device.Id).AsTask(ct);
                var state=source?.GetReport();
                if(state?.RemainingCapacityInMilliwattHours is int remaining&&remaining>=0&&
                   state.FullChargeCapacityInMilliwattHours is int capacity&&capacity>0&&remaining<=capacity)
                    levels[id]=(int)Math.Round(remaining*100d/capacity);
            }
        }catch(OperationCanceledException){}
        catch(Exception ex){Paths.Log("device-power",ex);}
        return levels;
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
        var power=ReadPower(ct);
        var parts=DeviceInventory.Parts(cancel);
        var byAddress=parts.Where(p=>p.Address!="").GroupBy(p=>p.Address).ToDictionary(g=>g.Key,g=>g.First().Group);
        var battery=parts.Where(p=>p.Level!=null).GroupBy(p=>p.Group).ToDictionary(g=>g.Key,g=>g.First().Level);
        foreach(var item in await power)battery[item.Key]=item.Value;
        parts=parts.Select(p=>p with {Level=battery.GetValueOrDefault(p.Group)??p.Level}).ToList();
        var found=new List<WirelessItem>();
        foreach(var part in parts.Where(p=>p.Address!=""&&p.Name!=""))
            found.Add(new(part.Group,part.Name,false,battery.GetValueOrDefault(part.Group)));
        // A single radio can be reported by the classic and LE stacks under
        // different identifiers. Reconcile addresses before attaching charge.
        var endpoints=new[]{(list:await activeLe,le:true,on:true),(list:await active,le:false,on:true),
            (list:await low,le:true,on:false),(list:await classic,le:false,on:false)};
        foreach(var pair in endpoints)foreach(var info in pair.list){
            string address=RadioAddress(Property(info,Address)?.ToString(),info.Id);
            string container=ContainerOf(info);
            if(container.Length!=0&&address.Length==12)byAddress.TryAdd(address,container);
        }
        foreach(var d in await native){
            string key=byAddress.GetValueOrDefault(d.Key,d.Key);
            found.Add(d with{Key=key,Charge=battery.GetValueOrDefault(key)});
        }
        var gatt=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach(var pair in endpoints)foreach(var info in pair.list){
            cancel.ThrowIfCancellationRequested();
            bool connected=pair.on||Property(info,Connected) is true;
            string container=ContainerOf(info);
            string address=RadioAddress(Property(info,Address)?.ToString(),info.Id);
            string key=byAddress.GetValueOrDefault(address,container.Length>0?container:address.Length>0?address:info.Id);
            int? percent=Percent(Property(info,Battery))??battery.GetValueOrDefault(key)??battery.GetValueOrDefault(container);
            if(live&&pair.le&&connected)gatt.TryAdd(key,info.Id);
            var name=info.Name.Trim();
            if(name=="")name=found.FirstOrDefault(x=>x.Key==key)?.Name??"Устройство Bluetooth";
            found.Add(new(key,name,connected,percent,pair.le));
        }
        if(gatt.Count>0&&!ct.IsCancellationRequested){
            using var read=CancellationTokenSource.CreateLinkedTokenSource(ct);
            read.CancelAfter(2150);
            using var slots=new SemaphoreSlim(3);
            async Task<(string Key,int? Charge)> ReadOne(KeyValuePair<string,string> entry){
                try{
                    await slots.WaitAsync(read.Token);
                    try{return (entry.Key,await GattCharge(entry.Value,read.Token));}
                    finally{slots.Release();}
                }catch(OperationCanceledException){return (entry.Key,null);}
            }
            foreach(var value in await Task.WhenAll(gatt.Select(ReadOne))){
                if(value.Charge==null)continue;
                for(int i=0;i<found.Count;i++)
                    if(found[i].Connected&&found[i].Key==value.Key)found[i]=found[i] with{Charge=value.Charge};
            }
        }
        cancel.ThrowIfCancellationRequested();
        return Merge(found.Concat(DeviceInventory.Receivers(parts)));
    }
}
