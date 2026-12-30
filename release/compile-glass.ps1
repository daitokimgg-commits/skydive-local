[CmdletBinding()]
param([string]$Source=(Join-Path $PSScriptRoot '..\Skydive\Glass.hlsl'),
      [string]$Output=(Join-Path $PSScriptRoot '..\Skydive\Assets\Glass.ps'))
$ErrorActionPreference='Stop'
if(-not ('SkyShaderBuild' -as [type])){
Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Runtime.InteropServices;
public static class SkyShaderBuild {
    [DllImport("d3dcompiler_47.dll", CharSet=CharSet.Ansi, ExactSpelling=true)]
    static extern int D3DCompile(byte[] bytes,UIntPtr length,string source,IntPtr defines,IntPtr include,
        string entry,string profile,uint flags,uint secondaryFlags,out IntPtr blob,out IntPtr errors);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate IntPtr Accessor(IntPtr blob);
    static IntPtr Invoke(IntPtr blob,int slot){
        var vt=Marshal.ReadIntPtr(blob);
        var fn=(Accessor)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(vt,slot*IntPtr.Size),typeof(Accessor));
        return fn(blob);
    }
    public static void Compile(string input,string output){
        var bytes=File.ReadAllBytes(input);
        IntPtr blob,errors;
        int hr=D3DCompile(bytes,(UIntPtr)bytes.Length,"Glass.hlsl",IntPtr.Zero,IntPtr.Zero,"main","ps_2_0",32768,0,out blob,out errors);
        try{
            if(hr<0)throw new InvalidOperationException(errors==IntPtr.Zero?"D3DCompile error "+hr:Marshal.PtrToStringAnsi(Invoke(errors,3)));
            var program=new byte[Invoke(blob,4).ToInt32()];
            Marshal.Copy(Invoke(blob,3),program,0,program.Length);
            File.WriteAllBytes(output,program);
        }finally{
            if(blob!=IntPtr.Zero)Marshal.Release(blob);
            if(errors!=IntPtr.Zero)Marshal.Release(errors);
        }
    }
}
'@
}
[SkyShaderBuild]::Compile([IO.Path]::GetFullPath($Source),[IO.Path]::GetFullPath($Output))
