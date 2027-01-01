using System.Numerics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Skydive;

// An orthographic mesh renderer for the always-on-top, per-pixel-alpha window.
// The head, eyes, brows, cheeks and hands share a transform and a depth buffer.
public sealed class SkySculpture
{
    internal static int Choice;
    internal int Variant {get;set;}=-1;
    internal static readonly string[] Names=["Скай","Юки","Манго","Мята","Луна"];
    int variant;
    V first,second,foot;
    private readonly int size;
    private readonly float[] depth;
    private readonly int[] pixels;
    private readonly WriteableBitmap image;
    private Matrix4x4 rotation;
    private float scale, center;
    private readonly Vertex[] prev = new Vertex[164], row = new Vertex[164];
    private readonly record struct Vertex(V Pos, V Color);
    private enum Material { Ocean, Eye, Dark, Pink, Pearl, Water, Key, Keybed, Light, Leaf }
    private static readonly V key = V.Normalize(new(-.48f,-.79f,.68f));
    private static readonly V soft = V.Normalize(new(-.38f,-.56f,.76f));
    private static readonly V white = new(255,255,255);
    private static readonly V aqua = new(76,194,249), purple = new(120,72,221);
    private static readonly V fill = V.Normalize(new(.74f,.06f,.66f));
    private static readonly V strip = V.Normalize(new(.62f,-.52f,.56f));
    private static readonly V bounce = V.Normalize(new(-.31f,.78f,.51f));
    private static readonly V glint = V.Normalize(new(-.31f,-.4f,.78f));
    private static readonly V shine = V.Normalize(new(.27f,.32f,.92f));
    private static readonly (float x, float y)[] circle = Enumerable.Range(0, 161).Select(j => (Cos(Tau*j/160),Sin(Tau*j/160))).ToArray();

    public SkySculpture(int pixelsPerSide)
    {
        size = pixelsPerSide;
        image = new WriteableBitmap(size,size,96,96,PixelFormats.Bgra32,null);
        depth = new float[size*size];
        pixels = new int[size*size];
    }

    static float Sat(float value) => Math.Clamp(value, 0, 1);
    static float Sq(float x) => x*x;
    static float P4(float x) => Sq(x*x);
    static float P8(float x) => Sq(P4(x));
    static float P16(float x) => Sq(P8(x));
    static float P32(float x) => Sq(P16(x));
    static float Light(V n, V l) => Math.Max(V.Dot(n,l),0);
    V Color(Material mat, V n, V local)
    {
        float nz = Sat(n.Z);
        float edge = Sq(1-nz);
        float k = Light(n,key);
        float f = Light(n,fill);
        float high = Light(n,soft);
        float right = Light(n,strip);
        float floor = Light(n,bounce);
        V c;
        if (mat == Material.Eye)
        {
            // Dark rounded glass; catch lights are in world space, irises in face space.
            float iris = Sat((local.Y+.04f)*1.8f)*Sat((1-Sq(local.X)*1.33f)*1.8f);
            c = new V(7,11,34) + iris*new V(20,37,77);
            c += new V(110,145,194) * (P8(high)*.42f + P16(right)*.24f + edge*.115f);
            c += white*(Sat(21*(Light(n,glint)-.883f)) + Sat(50*(Light(n,shine)-.962f))*.87f);
            return c;
        }
        if (mat == Material.Dark) return new V(12,13,44) + new V(21,27,42) * (k*.6f+edge*.65f);
        if (mat == Material.Pink) return new V(214,70,120) + new V(60,79,64) * (k+edge*.4f);
        if (mat == Material.Light) return new V(204,244,255);
        if (mat == Material.Leaf) return new V(45,133,66)+new V(62,116,54)*k;
        if (mat == Material.Keybed) return new V(19,28,69) + new V(28,53,82)*k + new V(89,116,140)*edge;
        if (mat == Material.Key) return new V(69,124,208) + new V(103,106,54)*k + new V(94,105,109)*edge;
        bool body = mat == Material.Ocean;
        if (body)
        {
            float tint = Sat(.5f+.31f*local.X+.48f*local.Y);
            c = V.Lerp(first,second,tint) * (.55f + .5f*k + .14f*f + .09f*nz);
            float milk = Sat(1-Sq(local.X)*1.56f-Sq(local.Y-.15f)*1.83f);
            c += new V(55,57,51)*Sq(milk);
            float blush = Sat(1 - Sq((Abs(local.X)-.576f)/.22f) - Sq((local.Y-.177f)/.121f));
            c = V.Lerp(c, new V(255,150,214),blush*.74f);
            float ao = Sat(1 - Sq((Abs(local.X)-.363f)/.27f) - Sq((local.Y+.045f)/.32f));
            c *= 1f-.17f*ao;
            c += foot*Sq(Sat(local.Y+.1f));
        }
        else c = (mat == Material.Water ? new V(55,192,237) : V.Lerp(first,second,.45f)) * (.56f+.54f*k+.12f*f+.10f*nz);
        // Wide softbox, narrow strip light, violet bounce, and a milky grazing edge.
        c += new V(73,121,153)*P8(high);
        c += new V(77,78,88)*P32(high);
        c += new V(90,116,130)*(P16(right)*.59f+P32(right)*.36f);
        c += new V(66,47,83)*P8(floor);
        c += new V(102,88,87)*Sq(f)*Sq(1-nz*.6f);
        c += new V(149,173,177)*(edge*(.75f+.25f*k));
        c += new V(65,91,117)*P16(Math.Max(-.80f*n.X-.56f*n.Y+.20f*nz,0));
        c += new V(107,73,137)*P16(Math.Max(.72f*n.X+.54f*n.Y+.427f*nz,0));
        return c;
    }

    void Triangle(Vertex a,Vertex b,Vertex c)
    {
        V u=b.Pos-a.Pos, v=c.Pos-a.Pos;
        float area=u.X*v.Y-u.Y*v.X;
        if (area <= .00005f) return;
        int left=Math.Max(0,(int)Ceiling(Min(a.Pos.X,Min(b.Pos.X,c.Pos.X))));
        int right=Math.Min(size-1,(int)Max(a.Pos.X,Max(b.Pos.X,c.Pos.X)));
        int top=Math.Max(0,(int)Ceiling(Min(a.Pos.Y,Min(b.Pos.Y,c.Pos.Y))));
        int bottom=Math.Min(size-1,(int)Max(a.Pos.Y,Max(b.Pos.Y,c.Pos.Y)));
        if(left>right || top>bottom) return;
        float inv=1/area;
        V ca=b.Color-a.Color,cb=c.Color-a.Color;
        for(int y=top; y<=bottom; y++)
        {
            float dy=y-a.Pos.Y;
            for(int x=left; x<=right; x++)
            {
                float dx=x-a.Pos.X;
                float s=(dx*v.Y-dy*v.X)*inv, t=(dy*u.X-dx*u.Y)*inv;
                if(s<-.00001f || t<-.00001f || s+t>1.00001f) continue;
                float z=a.Pos.Z+s*u.Z+t*v.Z;
                int p=y*size+x;
                if(z<=depth[p]) continue;
                depth[p]=z;
                V col=V.Clamp(a.Color+ca*s+cb*t,V.Zero,white);
                pixels[p]=unchecked((int)0xff000000) | ((int)col.X<<16) | ((int)col.Y<<8) | (int)col.Z;
            }
        }
    }

    void Orb(V origin,V radius,Material material,float angle=0, bool local=true, float roundness=1)
    {
        bool body = material==Material.Ocean;
        int slices = body ? 160 : material==Material.Eye ? 80 : radius.X>.1f ? 32 : 16;
        int rings = body ? 49 : material==Material.Eye ? 26 : radius.X>.1f ? 11 : 8;
        var rot=Matrix4x4.CreateRotationZ(angle);
        if(local) rot*=rotation;
        var offset=local? V.Transform(origin,rotation):origin;
        var normalRadius=V.One/radius;
        var previous=prev;var current=row;
        for(int i=0;i<=rings;i++)
        {
            float theta=(2.18f*i)/rings;
            float sin=Sin(theta), cos=Cos(theta);
            for (int j=0;j<=slices;j++)
            {
                var (x,y)=circle[j*(160/slices)];
                V dir=new(x*sin,y*sin,cos);
                V n=dir;
                if(body)
                {
                    float a=Tau*j/slices;
                    float lobes=.048f*Cos(7*a+.8f)+.019f*Cos(5*a-1.6f)+.013f*Cos(9*a-.3f);
                    float slope=-.336f*Sin(7*a+.8f)-.095f*Sin(5*a-1.6f)-.117f*Sin(9*a-.3f);
                    if(variant!=0){
                       float petals=variant switch{1=>8f,2=>5f,3=>3f,_=>6f};
                       float amplitude=variant switch{1=>.018f,2=>.078f,3=>.042f,_=>.087f};
                       float angleAt=petals*(a+1.57f);
                       lobes=amplitude*Cos(angleAt);
                       slope=-amplitude*petals*Sin(angleAt);
                   }
                   float r=1+lobes*P4(sin);
                    var up=new V(cos*x,cos*y,-sin);
                    var tang=new V(-y,x,0);
                    n=dir-(up*(4*lobes*cos)+tang*slope)*(sin*sin*sin/r);
                    dir*=r;
                }
                else if (roundness<1)
                {
                    static float SignPow(float a,float p)=>CopySign(Pow(Abs(a),p),a);
                    n = new V(SignPow(dir.X,2-roundness), SignPow(dir.Y,2-roundness), SignPow(dir.Z,2-roundness));
                    dir = new V(SignPow(dir.X,roundness), SignPow(dir.Y,roundness), SignPow(dir.Z,roundness));
                }
                V point=V.TransformNormal(dir*radius,rot)+offset;
                var normal=V.Normalize(V.TransformNormal(n*normalRadius,rot));
                V pos=new(center+scale*point.X,center+scale*point.Y,point.Z);
                current[j]=new Vertex(pos, Color(material,normal,dir));
                if(i==0 || j==0) continue;
                Triangle(previous[j-1],current[j-1],current[j]);
                Triangle(previous[j-1],current[j],previous[j]);
            }
            (previous,current)=(current,previous);
        }
    }

    void Stroke(float x,float y,float half,float thick,float slope,float bend, float zBias=0)
    {
        for(int j=-7;j<=7;j++)
        {
            float u=j/7f;
            float px=x+u*half;
            float py=y+bend*Sq(u)+slope*u;
            float z=.876f*Sqrt(Math.Max(.01f,1-px*px-py*py))+zBias;
            float h=thick*(1-.18f*u*u);
            Orb(new(px,py,z),new(h,h,h),Material.Dark);
        }
    }
    float easeX,easeY,easeRoll,easeScale=1,eyes=1,handX=.68f,handY=.59f,handSize,oldTime=-1,energy;
    double oldHop=-1,hop;
    public double EaseHop(double target,double t){double f=oldHop<0?1:1-Math.Exp(-11*Math.Clamp(t-oldHop,.01,.09));oldHop=t;hop+=(target-hop)*f;return hop;}
    volatile bool drawing;
    bool firstFrame=true;
    public BitmapSource Frame(Mood mood, float t, float x, float y, float level,bool defer=false)
    {
        if(drawing)return image;
        if(!defer||firstFrame){
            Rasterize(mood,t,x,y,level);
            image.WritePixels(new Int32Rect(0,0,size,size),pixels,size*4,0);
            firstFrame=false;
        }else Update(mood,t,x,y,level);
        return image;
    }
    private async void Update(Mood mood,float t,float x,float y,float level)
    {
        drawing=true;
        try{
            var owner=image.Dispatcher;
            await Task.Run(()=>Rasterize(mood,t,x,y,level)).ConfigureAwait(false);
            if(!owner.HasShutdownStarted)
                await owner.InvokeAsync(()=>image.WritePixels(new Int32Rect(0,0,size,size),pixels,size*4,0),
                    System.Windows.Threading.DispatcherPriority.Render);
        }catch(Exception e){Paths.Log("pet-frame",e);}
        finally{drawing=false;}
    }
    private void Rasterize(Mood mood,float t,float x,float y,float level)
    {
        variant=Variant<0?Choice:Variant;
        (first,second,foot)=variant switch{
            1=>(new V(255,208,206),new V(227,98,165),new V(36,34,16)),
            2=>(new V(255,207,75),new V(244,111,55),new V(66,21,15)),
            3=>(new V(106,236,163),new V(22,146,153),new V(13,42,45)),
            4=>(new V(166,127,254),new V(59,64,180),new V(80,40,67)),
            _=>(aqua,purple,new V(63,32,89))
        };
        Array.Clear(pixels);
        Array.Fill(depth,-4f);
        bool work=mood==Mood.Work, think=mood==Mood.Think, listen=mood==Mood.Listen;
        bool joy=mood is Mood.Joy or Mood.Love, sleep=mood==Mood.Sleep, sad=mood is Mood.Sad or Mood.Stop;
        bool surprised=mood is Mood.Surprise or Mood.Drag;
        bool dance=mood==Mood.Dance,film=mood==Mood.Cinema,peek=mood==Mood.Peek,stretch=mood==Mood.Stretch;
        float dt=oldTime<0||t<oldTime?.6f:Math.Clamp(t-oldTime,.01f,.09f);oldTime=t;
        float a=1-MathF.Exp(-dt*11f);energy+=(level-energy)*a;
        float beat=Sin(t*6.2f),pulse=Sin(t*(sleep?2:3.2f)),tap=Sin(t*12f);
        if(dance){x=.42f*Sin(t*3.1f);y=.2f+beat*.16f;}
        if(film){x=.48f+Sin(t*1.25f)*.21f;y=.35f+.12f*Sin(t*2.35f);}
        if(peek){x=Sin(t*2.35f)*.85f;y=-.28f;}
        if(stretch){x=.03f;y=-.5f;}
        if(work){x=.12f*Sin(t*6); y=.6f;}
        if(think){x=.54f;y=-.52f;}
        if(sleep||joy){x=0; y=0;}
        easeX+=(x-easeX)*a;easeY+=(y-easeY)*a;x=easeX;y=easeY;
        float yaw=x*.31f+.029f*Sin(t*2.35f), pitch=-y*.25f+.024f*pulse;
        float roll=dance?Sin(t*3.1f)*(.18f+.13f*energy):film?-.087f+.034f*Sin(t*2.1f):peek?.165f:think?-.19f:sleep?-.21f:work?.055f*Sin(t*9):joy?.14f*Sin(t*7):mood==Mood.Drag?.28f*pulse:.036f*pulse+x*.071f;
        easeRoll+=(roll-easeRoll)*a;roll=easeRoll;
        float breath=dance?(.025f+.04f*energy)*beat:work?.013f*tap:.012f*pulse;
        rotation=Matrix4x4.CreateScale(1-breath,1+breath,1)*Matrix4x4.CreateFromYawPitchRoll(yaw,pitch,roll);
        easeScale+=((mood==Mood.Watch?1.043f:1f)+(listen?.045f*energy:0)-easeScale)*a;
        scale=size*.371f*easeScale;
        center=(size-1)*.5f;
        Orb(V.Zero,new(1,.98f,.877f),Material.Ocean);
        if(variant==1){
            for(int i=-1;i<=1;i+=2){
                Orb(new(.58f*i,-.78f,.15f),new(.243f,.44f,.24f),Material.Ocean,.37f*i);
                Orb(new(.58f*i,-.83f,.34f),new(.115f,.293f,.079f),Material.Pink,.37f*i);
            }
        }
        if(variant==2){
            Orb(new(.16f,-.956f,.34f),new(.258f,.105f,.084f),Material.Leaf,-.53f+.05f*pulse);
            Orb(new(-.106f,-.96f,.29f),new(.193f,.096f,.074f),Material.Leaf,.38f);
        }
        if(variant==3){
            for(int i=-1;i<=1;i+=2){
                Orb(new(.94f*i,.01f,.09f),new(.252f,.38f,.272f),Material.Keybed,.18f*i);
                Orb(new(1.015f*i,.021f,.245f),new(.148f,.251f,.14f),Material.Pearl,.18f*i);
            }
        }
        if(variant==4){
            for(int j=0;j<3;j++){
                float sx=.43f+j*.124f,sy=-.611f+.084f*j;
                Orb(new(sx,sy,.877f*Sqrt(1-sx*sx-sy*sy)),new(.042f-j*.009f),Material.Light);
            }
        }
        float blink=1;
        foreach(float d in new[] { t%4.5f-2.67f,t%9.27f-.95f,t%9.27f-1.23f })
            if(Abs(d)<.145f){float f=Abs(d)/.145f;blink=Math.Min(blink,.035f+.965f*f*f*(3-2*f));}
        eyes+=((joy||sleep||stretch?.02f:1f)-eyes)*a;blink*=eyes;
        float hx=dance?.86f:film?.37f:stretch?.88f:sleep?.20f:joy?.82f:.85f;
        float hy=film?.56f:stretch?-.36f:sleep?.56f:joy?.175f:listen?.27f:.454f;
        handX+=(hx-handX)*a;handY+=(hy-handY)*a;
        handSize+=((dance||film||stretch||joy||listen||mood==Mood.Watch||sleep||mood==Mood.Drag?1f:0f)-handSize)*a;
        if(work)
        {
            Orb(new(0,.874f,1.05f),new(.727f,.146f,.057f),Material.Keybed,0,false,.33f);
            for(int j=-3;j<=3;j++)
                Orb(new(j*.18f,.85f,1.132f),new(.069f,.066f,.032f),j==((int)(t*15)%7)-3?Material.Light:Material.Key,0,false,.5f);
        }
        for(int i=-1;i<=1;i+=2)
        {
            float ex=i*.36f+x*.056f, ey=-.064f+y*.049f;
            float z=.875f*Sqrt(1-ex*ex-ey*ey);
            if(blink<.21f)
                Stroke(ex,ey,.145f,.042f,0,joy?.124f:-.062f);
            else
            {
                float h=.24f*blink*(surprised?1.14f:work?.81f:1);

                Orb(new(ex,ey,z+.017f),new(.17f,h,.113f),Material.Eye);
                if(work||think)
                    Stroke(ex,ey-.281f,.136f,.043f,-i*.061f,(think && i==1)?.04f:-.02f,.062f);
                else if(sad||surprised) Stroke(ex,ey-.365f,.113f,.031f,i*.052f,.036f);
            }
            if(work) Orb(new(i*.356f,.661f+i*.119f*tap,1.172f),new(.177f,.155f,.148f),Material.Pearl,i*.6f,false);
            else if(think && i<0) Orb(new(-.185f,.414f,.875f),new(.16f,.146f,.17f),Material.Pearl);
            else if(handSize>.06f)
            {
                bool wave=mood==Mood.Watch&&i>0;
                float ax=handX+(dance?.085f*Sin(t*3.1f+i):0);
                float ay=handY+(dance?-.21f+.24f*i*beat:wave?-.25f+.115f*Sin(t*7):joy?i*.15f*pulse:0);
                float depthZ=sleep||film?.83f:.49f;
                Orb(new(i*ax,ay,depthZ),new V(.153f,.184f,.169f)*handSize,Material.Pearl,i*.55f);
            }
        }
        if(joy||listen||surprised||sleep||mood==Mood.Speak)
        {
            float h=joy?.119f:sleep?.04f+.01f*pulse:listen?.047f+.078f*level:surprised?.104f:.05f+.072f*Abs(Sin(11*t));
            float w=joy?.147f:sleep?.07f:.09f;
            Orb(new(0,.29f,.836f),new(w,h,.031f),Material.Dark);
            if(!sleep) Orb(new(0,.29f+h*.52f,.866f),new(w*.62f,h*.39f,.014f),Material.Pink);
        }
        else if(work||sad)
        {
            Stroke(0,.26f,.111f,.032f,0,sad?.08f:.033f);
            if(work)
            {
                Orb(new(.058f,.316f,.856f),new(.049f,.052f,.02f),Material.Pink);
                Orb(new(-.862f,-.46f+.06f*(1+Sin(t*7)),.487f),new(.066f,.126f,.071f),Material.Water,.2f);
            }
        }
        else if(think) Stroke(.035f,.267f,.076f,.027f,-.013f,0);
        else Stroke(0,.291f,.121f,.031f,0,-.074f);
    }
}
