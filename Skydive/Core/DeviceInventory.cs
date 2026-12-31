using System.Runtime.InteropServices;
namespace Skydive;

// Read existing device nodes only. No raw HID access, pairing or radio inquiry.
internal static class DeviceInventory
{
    [StructLayout(LayoutKind.Sequential)]struct Node{public int Size;public Guid Class;public uint Id;public nint Reserved;}
    [StructLayout(LayoutKind.Sequential)]struct PropertyKey(Guid group,uint pid){public Guid Group=group;public uint Id=pid;}
    [DllImport("setupapi.dll",CharSet=CharSet.Unicode)]static extern nint SetupDiGetClassDevsW(nint cls,string? filter,nint parent,uint flags);
    [DllImport("setupapi.dll")]static extern bool SetupDiEnumDeviceInfo(nint set,uint i,ref Node node);
    [DllImport("setupapi.dll",CharSet=CharSet.Unicode)]static extern bool SetupDiGetDeviceInstanceIdW(nint set,ref Node node,StringBuilder id,int size,out int need);
    [DllImport("setupapi.dll")]static extern bool SetupDiDestroyDeviceInfoList(nint set);
    [DllImport("setupapi.dll")]static extern bool SetupDiGetDevicePropertyW(nint set,ref Node node,ref PropertyKey key,out uint type,[Out]byte[] bytes,int size,out int count,uint flags);
    [StructLayout(LayoutKind.Sequential)]struct Search{public int Size,Authenticated,Remembered,Unknown,Connected,Inquiry;public byte Timeout;public nint Radio;}
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]struct Info{
        public int Size;public ulong Address;public uint Class;
        public int Connected,Remembered,Authenticated;
        public long T1,T2,T3,T4;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=248)]public string? Name;
    }
    [DllImport("bthprops.cpl"),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]static extern nint BluetoothFindFirstDevice(ref Search search,ref Info info);
    [DllImport("bthprops.cpl"),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]static extern bool BluetoothFindNextDevice(nint cursor,ref Info info);
    [DllImport("bthprops.cpl"),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]static extern bool BluetoothFindDeviceClose(nint cursor);
    static readonly PropertyKey Container=new(new("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c"),2);
    static readonly PropertyKey Battery=new(new("104EA319-6EE2-4701-BD47-8DDBF425BBE5"),2);
    static readonly PropertyKey Bus=new(new("540b947e-8b40-45bc-a8a2-6a0b894cbda2"),4);
    static readonly PropertyKey Friendly=new(new("a45c254e-df1c-4efd-8020-67d146a850e0"),14);
    static readonly Guid Keyboard=new("4d36e96b-e325-11ce-bfc1-08002be10318"),Mouse=new("4d36e96f-e325-11ce-bfc1-08002be10318");
    internal sealed record Part(string Group,string Address,string Name,bool Keyboard,bool Mouse,bool Radio,bool Usb,int? Level);
    internal static List<Part> Parts(CancellationToken ct)
    {
        var list=new List<Part>();
        var set=SetupDiGetClassDevsW(0,null,0,6); // present, all classes
        if(set==-1)return list;
        try{
            var node=new Node{Size=Marshal.SizeOf<Node>()};
            var id=new StringBuilder(512);var data=new byte[1024];
            int Get(PropertyKey key)=>SetupDiGetDevicePropertyW(set,ref node,ref key,out _,data,data.Length,out int n,0)?n:0;
            string Name(PropertyKey key)=>Get(key) is int n&&n>=2?Encoding.Unicode.GetString(data,0,n).TrimEnd('\0').Trim():"";
            for(uint i=0;SetupDiEnumDeviceInfo(set,i,ref node);i++){
                ct.ThrowIfCancellationRequested();
                if(!SetupDiGetDeviceInstanceIdW(set,ref node,id,id.Capacity,out _))continue;
                string path=id.ToString().ToUpperInvariant();
                bool bt=path.StartsWith("BTHENUM\\")||path.StartsWith("BTHLE");
                bool usb=path.StartsWith(@"USB\VID_");
                if(!bt&&!usb&&!path.StartsWith(@"HID\"))continue;
                if(Get(Container)!=16)continue;
                var group=new Guid(data.AsSpan(0,16));
                if(group==Guid.Empty||group==new Guid("00000000-0000-0000-ffff-ffffffffffff"))continue;
                string mac=bt?Regex.Match(path,@"(?:DEV_|BLUETOOTHDEVICE_)([0-9A-F]{12})").Groups[1].Value:"";
                var name=usb?Name(Bus):mac.Length>0?Name(Friendly):"";
                int? level=Get(Battery) switch{
                    1=>DockDevices.Percent(data[0]),2=>DockDevices.Percent(BitConverter.ToUInt16(data)),4=>DockDevices.Percent(BitConverter.ToUInt32(data)),_=>null};
                list.Add(new(group.ToString("N"),mac,name,node.Class==Keyboard,node.Class==Mouse,bt,usb,level));
            }
        }finally{SetupDiDestroyDeviceInfoList(set);}
        return list;
    }
    internal static IEnumerable<WirelessItem> Receivers(IEnumerable<Part> parts)
    {
        foreach(var g in parts.GroupBy(p=>p.Group)){
            if(g.Any(p=>p.Radio)||!g.Any(p=>p.Usb))continue;
            string bus=g.FirstOrDefault(p=>p.Usb&&p.Name!="")?.Name??"";
            bool receiver=Regex.IsMatch(bus,@"receiver|dongle|при[её]мник|2[.,]4\s*g|wireless",RegexOptions.IgnoreCase);
            bool mouse=Regex.IsMatch(bus,"mouse|мыш",RegexOptions.IgnoreCase);
            bool keyboard=!mouse&&g.Any(p=>p.Keyboard);
            if(!keyboard&&!g.Any(p=>p.Mouse))continue;
            if(!receiver&&!mouse&&!Regex.IsMatch(bus,"keyboard|клавиат",RegexOptions.IgnoreCase))continue;
            var name=keyboard?"Клавиатура":"Мышь";
            if(bus.Length>0&&!receiver)name=bus;
            yield return new(g.Key,name,true,g.Select(p=>p.Level).FirstOrDefault(n=>n.HasValue),false,receiver?"Приёмник USB":"USB");
        }
    }
    internal static List<WirelessItem> Classic()
    {
        var rows=new List<WirelessItem>();
        try{
            var search=new Search{Size=Marshal.SizeOf<Search>(),Authenticated=1,Remembered=1,Connected=1};
            var info=new Info{Size=Marshal.SizeOf<Info>()};
            var cursor=BluetoothFindFirstDevice(ref search,ref info);
            if(cursor==0)return rows;
            try{
                do{
                    if(info.Name?.Trim() is {Length:>0} name)rows.Add(new(info.Address.ToString("X12"),name,info.Connected!=0,null));
                }while(BluetoothFindNextDevice(cursor,ref info));
            }finally{BluetoothFindDeviceClose(cursor);}
        }catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
        return rows;
    }
}
