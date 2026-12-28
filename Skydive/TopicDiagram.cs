using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
namespace Skydive;

// An offline illustration uses the material itself as an outline, with no external requests.
internal static class TopicDiagram
{
    internal static string Render(string title,List<OfficeBlock> parts,OfficeLook look,string folder,bool portrait)
    {
        int w=portrait?890:1600,h=portrait?1080:510;
        using var bitmap=new Bitmap(w,h);
        using var g=Graphics.FromImage(bitmap);
        g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
        Color Tone(string hex)=>ColorTranslator.FromHtml("#"+hex);
        g.Clear(Tone(look.Paper));
        using var ink=new SolidBrush(Tone(look.Ink));
        using var accent=new SolidBrush(Tone(look.Accent));
        using var wire=new Pen(Color.FromArgb(95,accent.Color),4);
        using var format=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center,Trimming=StringTrimming.EllipsisWord};
        void Label(string s,RectangleF area,Brush color,int size){
            for(int pt=size;pt>=22;pt-=2){
                using var font=new Font(look.Font,pt,FontStyle.Bold,GraphicsUnit.Pixel);
                if(pt>22&&g.MeasureString(s,font,(int)area.Width).Height>area.Height)continue;
                g.DrawString(s,font,color,area,format);break;
            }
        }
        var entries=parts.Count>1?parts.Select(b=>b.Title).ToArray():
            Regex.Split(parts[0].Body,@"(?<=[.!?])\s+").Where(s=>s.Length>10).Select(s=>Agent.Shorten(s,88)).ToArray();
        if(entries.Length==0)entries=[parts[0].Title];
        var nodes=entries.Length>3?new[]{entries[0],entries[entries.Length/2],entries[^1]}:entries;
        Label(title,new(50,22,w-100,portrait?202:115),accent,portrait?54:51);
        int n=nodes.Length;
        for(int i=0;i<n;i++){
            int x=portrait?120:(2*i+1)*w/(2*n),y=portrait?245+(2*i+1)*770/(2*n):219;
            if(i+1<n)g.DrawLine(wire,x,y,portrait?x:x+w/n,portrait?y+770/n:y);
            g.FillEllipse(accent,x-44,y-44,88,88);
            Label((i+1).ToString("00"),new(x-44,y-44,88,88),Brushes.White,34);
            var rect=portrait?new RectangleF(195,y-110,w-255,220):new RectangleF(x-w/(2*n)+36,289,w/n-72,180);
            Label(nodes[i],rect,ink,portrait?42:40);
        }
        string path=Path.Combine(folder,"План по теме.png");
        bitmap.Save(path,ImageFormat.Png);
        return path;
    }
}
