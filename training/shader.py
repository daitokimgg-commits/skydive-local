"""Rebuild Assets/Glass.ps with the Windows Direct3D shader compiler."""
import ctypes as c
from pathlib import Path
src=Path('Skydive/Glass.hlsl').read_bytes()
lib=c.WinDLL('d3dcompiler_47.dll')
def data(ptr):
    obj=c.cast(ptr,c.POINTER(c.POINTER(c.c_void_p))).contents
    start=c.WINFUNCTYPE(c.c_void_p,c.c_void_p)(obj[3])(ptr)
    n=c.WINFUNCTYPE(c.c_size_t,c.c_void_p)(obj[4])(ptr)
    return c.string_at(start,n)
out=c.c_void_p()
err=c.c_void_p()
result=lib.D3DCompile(src,c.c_size_t(len(src)),b"Glass.hlsl",None,None,b"main",b"ps_2_0",1<<15,0,c.byref(out),c.byref(err))
if err: print(data(err).decode('utf8',errors='replace'))
if result!=0: raise SystemExit(1)
b=data(out)
print(len(b))
Path("Skydive/Assets/Glass.ps").write_bytes(b)
