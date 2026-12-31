using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Controls;

namespace Skydive;

public partial class Studio
{
    static readonly string[] TabPages=["home","apps","library","voice","personal"];
    bool pressingTab,draggingTab;
    double downTabX,tabOffset;
    int tabStart;

    internal static int TabAt(double x,double width)=>width<=0?0:
        Math.Clamp((int)Math.Floor(x*TabPages.Length/width),0,TabPages.Length-1);
    void BindTabDrag()
    {
        TabRow.PreviewMouseLeftButtonDown+=(_,e)=>{
            if(TabRow.ActualWidth<=1||!TabRow.CaptureMouse())return;
            e.Handled=true;
            BeginTab(e.GetPosition(TabRow).X);
        };
        TabRow.PreviewMouseMove+=(_,e)=>{
            if(!pressingTab||!TabRow.IsMouseCaptured)return;
            DragTab(e.GetPosition(TabRow).X);
            e.Handled=true;
        };
        TabRow.PreviewMouseLeftButtonUp+=(_,e)=>{
            if(!pressingTab)return;
            e.Handled=true;
            EndTab(e.GetPosition(TabRow).X);
        };
        TabRow.LostMouseCapture+=(_,_)=>{if(pressingTab)EndTab(downTabX,true);};
        PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.Escape&&pressingTab){EndTab(downTabX,true);e.Handled=true;return;}
            if(e.Key!=Key.Tab||!Keyboard.Modifiers.HasFlag(ModifierKeys.Control))return;
            int index=Array.IndexOf(TabPages,Page);
            int step=Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)?-1:1;
            Go(TabPages[index<0?0:(index+TabPages.Length+step)%TabPages.Length]);
            e.Handled=true;
        };
    }
    internal void BeginTab(double x)
    {
        pressingTab=true;draggingTab=false;
        downTabX=x;tabStart=TabAt(x,TabRow.ActualWidth);
        double width=TabRow.ActualWidth/TabPages.Length;
        tabOffset=tabStart==Array.IndexOf(TabPages,Page)?x-tabStart*width:width/2;
    }
    internal void DragTab(double x)
    {
        if(!pressingTab||(!draggingTab&&Math.Abs(x-downTabX)<3))return;
        double width=TabRow.ActualWidth/TabPages.Length;
        if(width<=1)return;
        if(!draggingTab){
            draggingTab=true;
            TabLens.Visibility=Visibility.Visible;
            TabLens.BeginAnimation(WidthProperty,null);
            TabLens.RenderTransform=new TranslateTransform();
            TabLens.RenderTransformOrigin=new Point(0,.5);
            TabLens.BorderThickness=new Thickness(1.35);
        }
        var move=(TranslateTransform)TabLens.RenderTransform;
        double left=Math.Clamp(x-tabOffset,0,TabRow.ActualWidth-width);
        double swell=Motion.CalmNow?0:Math.Min(12,4+Math.Abs(left-move.X)*.25);
        TabLens.Width=width+swell;
        move.X=Math.Clamp(left-swell*.5,0,Math.Max(0,TabRow.ActualWidth-TabLens.Width));
    }
    internal void EndTab(double x,bool cancel=false)
    {
        if(!pressingTab)return;
        bool moved=draggingTab;
        pressingTab=draggingTab=false;
        if(TabRow.IsMouseCaptured)TabRow.ReleaseMouseCapture();
        TabLens.BorderThickness=new Thickness(1);
        TabLens.RenderTransformOrigin=new Point();
        if(cancel){PlaceLens(true);return;}
        double width=TabRow.ActualWidth/TabPages.Length;
        int target=moved?TabAt(x-tabOffset+width*.5,TabRow.ActualWidth):tabStart;
        if(Page==TabPages[target])PlaceLens(true);else Go(TabPages[target]);
    }
}
