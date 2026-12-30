// Input is the live backing texture. Curvature is expressed in device-independent units.
sampler2D Surface : register(s0);
float4 Size : register(c0);
float4 Optics : register(c1);
float4 main(float2 uv:TEXCOORD0) : COLOR0 {
    float2 pos=(uv-.5)*Size.xy;
    float2 d=max(abs(pos)-.5*Size.xy+Size.z,0);
    float len=length(d);
    float edge=saturate(1+(len-Size.z)*Size.w);
    float shape=1-sqrt(max(.01,1-edge*edge));
    float2 normal=d * rsqrt(max(dot(d,d),1)) * sign(pos);
    float2 ray=(uv-.5)*.986+.5-normal*Optics.xy*(shape*1.52);
    float2 r=Optics.xy*(.36-.26*Optics.z);
    float3 c=tex2D(Surface,ray).rgb;
    float3 haze=tex2D(Surface,ray+r).rgb+tex2D(Surface,ray-r).rgb;
    haze+=tex2D(Surface,ray+float2(-r.x,r.y)).rgb+tex2D(Surface,ray+float2(r.x,-r.y)).rgb;
    c=lerp(haze*.25,c,saturate(Optics.z*.63+shape));
    float luma=dot(c,float3(.299,.587,.114));
    c=(c+(c-luma)*.14)*(1-Optics.w*saturate((luma-.29)*1.41));
    return float4(c+shape*.055,1);
}
