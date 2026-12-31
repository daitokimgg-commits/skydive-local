using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using static System.Math;

namespace Skydive;

internal sealed partial class GlassMenu
{
    const double Neck=19;
    Island? attached;
    bool reverse,leaving;
    Rect cap,drawer;
    double amount,originalOpacity;
    TimeSpan? lastFrame;
    readonly Grid mirror=new(){Background=Brushes.Transparent};
    // A single outline encircles both lobes. The two sides of the neck
    // are tangent to the flat parts of each rounded rectangle.
    internal static Geometry JoinedShape(Rect cap,Rect drawer,double t,bool reverse)
    {
        double f=Clamp(t,0,1);
        double grow=1-Pow(1-f,3);
        double join=Clamp(cap.Left+cap.Width*.5,drawer.Left+46,drawer.Right-46);
        var head=new RectangleGeometry(cap,cap.Height*.5,cap.Height*.5);
        Geometry result=head;
        if(f>.001){
            double h=drawer.Height*grow;
            double w=9+(drawer.Width-9)*grow;
            double left=join+(drawer.Left+drawer.Width*.5-join)*grow-w*.5;
            var body=new Rect(left,cap.Bottom+(drawer.Top-cap.Bottom)*Min(1,f*4),w,h);
            double radius=Min(30,Min(w*.23,h*.4));
            var bottom=new RectangleGeometry(body,radius,radius);
            double y=cap.Bottom,b=body.Top,cy=(b+y)*.5;
            double room=Min(Min(join-body.Left,body.Right-join)-radius,Min(join-cap.Left,cap.Right-join)-cap.Height*.5);
            double flare=Max(1,Min(55,room-1));
            double waist=Max(.7,flare*.46);
            var bridge=new StreamGeometry();
            using(var g=bridge.Open()){
                double inset=Min(1,h*.2);
                g.BeginFigure(new(join-flare,y-inset),true,true);
                g.LineTo(new(join+flare,y-inset),true,false);
                g.LineTo(new(join+flare,y),true,false);
                g.BezierTo(new(join+waist+1,y),new(join+waist,cy-3),new(join+waist,cy),true,true);
                g.BezierTo(new(join+waist,cy+3),new(join+waist+1,b),new(join+flare,b),true,true);
                g.LineTo(new(join+flare,b+inset),true,false);
                g.LineTo(new(join-flare,b+inset),true,false);
                g.LineTo(new(join-flare,b),true,false);
                g.BezierTo(new(join-waist-1,b),new(join-waist,cy+3),new(join-waist,cy),true,true);
                g.BezierTo(new(join-waist,cy-3),new(join-waist-1,y),new(join-flare,y),true,true);
            }
            result=Geometry.Combine(Geometry.Combine(head,bridge,GeometryCombineMode.Union,null),bottom,GeometryCombineMode.Union,null);
        }
        if(reverse)result.Transform=new ScaleTransform(1,-1,0,drawer.Bottom*.5);
        result.Freeze();return result;
    }

    internal bool DisplayJoined(Island sky)
    {
        var top=sky.Optic;
        if(!sky.IsVisible||!top.IsVisible||top.ActualWidth<150||top.ActualHeight<28||top.ActualHeight>108||
            sky.Satellite.IsVisible)return false;
        var at=top.PointToScreen(new Point());
        var area=System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point((int)at.X,(int)at.Y)).WorkingArea;
        var src=HwndSource.FromHwnd(new WindowInteropHelper(this).EnsureHandle())!;
        var matrix=src.CompositionTarget.TransformFromDevice;
        Point anchor=matrix.Transform(at),lo=matrix.Transform(new Point(area.Left,area.Top)),hi=matrix.Transform(new Point(area.Right,area.Bottom));
        double cw=top.ActualWidth,ch=top.ActualHeight;
        double below=hi.Y-anchor.Y-ch-Neck-12,above=anchor.Y-lo.Y-Neck-12;
        reverse=below<420&&above>below;
        double room=Min(548,reverse?above:below);
        if(room<190||cw>hi.X-lo.X-8)return false;
        double dw=Min(hi.X-lo.X-18,Max(290,Min(340,cw+22)));
        if(dw<230)return false;
        double cx=anchor.X+cw/2;
        double bx=Clamp(cx-dw*.5,lo.X+9,hi.X-dw-9);
        if(panel.Child is DockPanel rows)rows.Children[0].Visibility=Visibility.Collapsed;
        foreach(var button in items.Children.OfType<Button>()){button.Height=34;button.Margin=new Thickness(0,.5,0,.5);}
        panel.Background=Brushes.Transparent;
        panel.Measure(new Size(dw,room));
        double dh=Min(room,Ceiling(panel.DesiredSize.Height));
        double left=Min(anchor.X,bx);
        double width=Max(anchor.X+cw,bx+dw)-left;
        double height=ch+Neck+dh;
        cap=new Rect(anchor.X-left,0,cw,ch);
        drawer=new Rect(bx-left,ch+Neck,dw,dh);
        SizeToContent=SizeToContent.Manual;MaxHeight=height+21;
        Width=width+20;Height=height+20;
        Left=left-10;Top=anchor.Y-10-(reverse?dh+Neck:0);
        panel.Margin=new Thickness(drawer.Left+2,reverse?2:drawer.Top+2,width-drawer.Right+2,reverse?ch+Neck+2:2);
        // Keep one live copy of the actual island content, without its old rim.
        mirror.Margin=new Thickness(cap.Left,reverse?height-ch:0,width-cap.Right,reverse?0:height-ch);
        void Reflect(FrameworkElement element){
            if(!element.IsVisible||element.ActualWidth<1||element.ActualHeight<1)return;
            var p=element.TranslatePoint(new Point(),top);
            var r=new Rect(0,0,element.ActualWidth,element.ActualHeight);
            mirror.Children.Add(new Border{
                IsHitTestVisible=false,Width=r.Width,Height=r.Height,
                HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,
                RenderTransform=new TranslateTransform(p.X-(element==sky.Pet?5:0),p.Y-(element==sky.Pet?5:0)),
                Background=new VisualBrush(element){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=r,Stretch=Stretch.Fill,AutoLayoutContent=false}
            });
        }
        Reflect(sky.CapsuleFace);Reflect(sky.Pet);
        mirror.MouseLeftButtonUp+=(_,e)=>{e.Handled=true;DismissGlass();};
        mirror.MouseRightButtonUp+=(_,e)=>{e.Handled=true;DismissGlass();};
        root.Children.Add(mirror);
        panel.Opacity=0;
        attached=sky;originalOpacity=sky.Opacity;
        Closed+=(_,_)=>Detach();
        sky.LocationChanged+=OwnerChanged;sky.SizeChanged+=SizeChangedOwner;
        sky.IsVisibleChanged+=VisibilityChangedOwner;
        DrawJoined(Motion.CalmNow?1:0);
        try{
            Show();UpdateLayout();
            sky.Opacity=0;Activate();shown=true;
            if(!Motion.CalmNow)CompositionTarget.Rendering+=Advance;
            Optic.Schedule();
        }catch{Detach();throw;}
        return true;
    }
    void OwnerChanged(object? s,EventArgs e){if(shown)Close();}
    void SizeChangedOwner(object s,SizeChangedEventArgs e){if(shown)Close();}
    void VisibilityChangedOwner(object s,DependencyPropertyChangedEventArgs e){if(shown&&!Equals(e.NewValue,true))Close();}
    void DrawJoined(double p)
    {
        amount=p;
        var shape=JoinedShape(cap,drawer,p,reverse);
        Optic.Contour(shape);
        double v=Clamp((p-.27)/.6,0,1);
        panel.Opacity=v*v*(3-2*v);
        panel.IsHitTestVisible=p>.65;
        if(p<1){
            var clip=shape.Clone();
            var transform=new TransformGroup();
            if(reverse)transform.Children.Add(new ScaleTransform(1,-1,0,drawer.Bottom*.5));
            transform.Children.Add(new TranslateTransform(-panel.Margin.Left,-panel.Margin.Top));
            clip.Transform=transform;clip.Freeze();
            panel.Clip=clip;
        }else panel.Clip=null;
    }
    void Advance(object? sender,EventArgs e)
    {
        if(attached==null)return;
        var now=((RenderingEventArgs)e).RenderingTime;
        double dt=Clamp((now-(lastFrame??now)).TotalMilliseconds,0,45);
        lastFrame=now;
        if(dt==0)return;
        double next=Clamp(amount+dt*(leaving?-1d/185:1d/325),0,1);
        DrawJoined(next);
        if(next is 0 or 1){
            CompositionTarget.Rendering-=Advance;lastFrame=null;
            if(leaving)Close();
        }
    }
    void DismissGlass()
    {
        if(attached==null||Motion.CalmNow){Close();return;}
        if(leaving)return;
        leaving=true;IsHitTestVisible=false;
        CompositionTarget.Rendering-=Advance;
        CompositionTarget.Rendering+=Advance;
    }
    void Detach()
    {
        shown=false;
        CompositionTarget.Rendering-=Advance;
        if(attached is not {} sky)return;
        attached=null;
        sky.LocationChanged-=OwnerChanged;sky.SizeChanged-=SizeChangedOwner;
        sky.IsVisibleChanged-=VisibilityChangedOwner;
        sky.Opacity=originalOpacity;
        mirror.Children.Clear();
    }
}
