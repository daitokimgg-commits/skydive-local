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
    internal static Geometry JoinedShape(Rect cap,Rect drawer,double t,bool reverse,double height=0)
    {
        // Trace a single perimeter, including both shoulders of the moving neck.
        double f=Clamp(t,0,1);
        double grow=f*f*(3-2*f);
        double cx=cap.Left+cap.Width*.5,dx=drawer.Left+drawer.Width*.5-cx;
        double r=cap.Height*.5;
        double anchor=cx+Clamp(dx*.36,-Max(0,cap.Width*.5-r-28),Max(0,cap.Width*.5-r-28))*grow;
        double bodyCentre=anchor+(cx+dx-anchor)*grow;
        double w=9+(drawer.Width-9)*grow,h=Max(.05,drawer.Height*grow);
        double y=cap.Bottom,b=y+(drawer.Top-y)*Min(1,grow*4.8);
        double bottom=b+h,left=bodyCentre-w*.5,right=left+w;
        double c=Min(30,Min(w*.24,h*.35));
        double tip=bodyCentre-Clamp(dx*.23*grow,-w*.16,w*.16);
        double limit=Min(Min(tip-left,right-tip)-c,Min(anchor-cap.Left,cap.Right-anchor)-r);
        double flare=Max(.5,Min(54,limit-.5));
        double waist=Max(.2,flare*(.46-.18*Clamp((b-y-19)/135,0,1)));
        double span=b-y,mid=(b+y)*.5,centre=(tip+anchor)*.5;
        double drift=(tip-anchor)*.18;
        var path=new StreamGeometry();
        using(var g=path.Open()){
            void Line(double x,double yy)=>g.LineTo(new(x,yy),true,false);
            void Arc(double x,double yy,double radius)=>g.ArcTo(new(x,yy),new Size(radius,radius),0,
                false,SweepDirection.Clockwise,true,true);
            g.BeginFigure(new(cap.Left+r,cap.Top),true,true);
            Line(cap.Right-r,cap.Top);
            Arc(cap.Right-r,y,r);
            if(f>.001){
                Line(anchor+flare,y);
                g.BezierTo(new(anchor+waist,y),new(centre+waist-drift,mid-span*.19),new(centre+waist,mid),true,true);
                g.BezierTo(new(centre+waist+drift,mid+span*.19),new(tip+waist,b),new(tip+flare,b),true,true);
                Line(right-c,b);Arc(right,b+c,c);
                Line(right,bottom-c);Arc(right-c,bottom,c);
                Line(left+c,bottom);Arc(left,bottom-c,c);
                Line(left,b+c);Arc(left+c,b,c);
                Line(tip-flare,b);
                g.BezierTo(new(tip-waist,b),new(centre-waist+drift,mid+span*.19),new(centre-waist,mid),true,true);
                g.BezierTo(new(centre-waist-drift,mid-span*.19),new(anchor-waist,y),new(anchor-flare,y),true,true);
            }
            Line(cap.Left+r,y);Arc(cap.Left+r,cap.Top,r);
        }
        if(reverse)path.Transform=new ScaleTransform(1,-1,0,(height>0?height:drawer.Bottom)*.5);
        path.Freeze();
        return path;
    }
    readonly TranslateTransform shift=new();
    Rect original;
    double stageWidth,stageHeight;
    internal void MoveJoined(Vector delta)
    {
        drawer.X=Clamp(original.X+delta.X,0,Max(0,stageWidth-drawer.Width));
        drawer.Y=Clamp(original.Y+(reverse?-delta.Y:delta.Y),cap.Bottom+10,
            Max(cap.Bottom+10,stageHeight-drawer.Height));
        shift.X=drawer.X-original.X;shift.Y=(drawer.Y-original.Y)*(reverse?-1:1);
        DrawJoined(amount);
    }
    void HandleDrag(DockPanel rows)
    {
        var handle=new Grid{Height=18,Cursor=Cursors.SizeAll,Background=Brushes.Transparent,
            ToolTip="Потяни меню • двойной щелчок вернёт его в центр"};
        var grip=new Border{Width=44,Height=4,CornerRadius=new CornerRadius(2),Opacity=.56};
        grip.SetResourceReference(Border.BackgroundProperty,"GlassInk");
        handle.Children.Add(grip);
        DockPanel.SetDock(handle,Dock.Top);
        rows.Children.Insert(0,handle);
        Point start=default;Vector offset=default;
        handle.MouseLeftButtonDown+=(_,e)=>{
            e.Handled=true;
            if(e.ClickCount==2){MoveJoined(default);return;}
            start=e.GetPosition(root);
            offset=new(shift.X,shift.Y);
            handle.CaptureMouse();
        };
        handle.MouseMove+=(_,e)=>{
            if(!handle.IsMouseCaptured)return;
            if(e.LeftButton==MouseButtonState.Released){handle.ReleaseMouseCapture();return;}
            MoveJoined(offset+(e.GetPosition(root)-start));
            e.Handled=true;
        };
        handle.MouseLeftButtonUp+=(_,e)=>{
            if(handle.IsMouseCaptured){MoveJoined(offset+(e.GetPosition(root)-start));handle.ReleaseMouseCapture();e.Handled=true;}
        };
        handle.MouseEnter+=(_,_)=>grip.Opacity=.94;
        handle.MouseLeave+=(_,_)=>grip.Opacity=.56;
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
        double room=Min(612,reverse?above:below);
        if(room<190||cw>hi.X-lo.X-8)return false;
        double dw=Min(hi.X-lo.X-18,Max(290,Min(340,cw+22)));
        if(dw<230)return false;
        double cx=anchor.X+cw/2;
        double bx=Clamp(cx-dw*.5,lo.X+9,hi.X-dw-9);
        if(panel.Child is DockPanel rows){rows.Children[0].Visibility=Visibility.Collapsed;HandleDrag(rows);}
        foreach(var button in items.Children.OfType<Button>()){button.Height=34;button.Margin=new Thickness(0,.5,0,.5);}
        panel.Background=Brushes.Transparent;
        panel.Measure(new Size(dw,room));
        double dh=Min(room,Ceiling(panel.DesiredSize.Height));
        double left=Min(anchor.X,Max(lo.X+9,bx-235));
        double width=stageWidth=Max(anchor.X+cw,Min(hi.X-9,bx+dw+235))-left;
        double height=stageHeight=ch+Neck+Min(dh+186,reverse?above:below);
        cap=new Rect(anchor.X-left,0,cw,ch);
        original=drawer=new Rect(bx-left,ch+Neck,dw,dh);
        panel.RenderTransform=shift;
        SizeToContent=SizeToContent.Manual;MaxHeight=height+21;
        Width=width+20;Height=height+20;
        Left=left-10;Top=anchor.Y-10-(reverse?height-ch:0);
        panel.Margin=new Thickness(drawer.Left+2,(reverse?height-drawer.Bottom:drawer.Top)+2,width-drawer.Right+2,(reverse?drawer.Top:height-drawer.Bottom)+2);
        // Keep one live copy of the actual island content, without its old rim.
        mirror.Margin=new Thickness(cap.Left,reverse?height-ch:0,width-cap.Right,reverse?0:height-ch);
        void Reflect(FrameworkElement element){
            if(!element.IsVisible||element.ActualWidth<1||element.ActualHeight<1)return;
            var p=element.TranslatePoint(new Point(),top);
            var r=new Rect(0,0,element.ActualWidth,element.ActualHeight);
            mirror.Children.Add(new Border{
                IsHitTestVisible=false,Width=r.Width,Height=r.Height,
                HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,
                RenderTransform=new TranslateTransform(p.X,p.Y),
                Background=new VisualBrush(element){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=r,Stretch=Stretch.Fill,AutoLayoutContent=false}
            });
        }
        Reflect(sky.CapsuleFace);
        // A VisualBrush on the oversized source avatar clips its crown and feet.
        // Lay out a complete avatar directly within the visible lobe instead.
        if(sky.Pet.IsVisible){
            double side=Min(59,ch-3);
            mirror.Children.Add(new Companion{Width=side,Height=side,HorizontalAlignment=HorizontalAlignment.Left,
                VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(3,0,0,0),
                IsHitTestVisible=false,State=sky.Pet.State,Reduced=sky.Pet.Reduced,Follow=sky.Pet.Follow});
        }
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
        var shape=JoinedShape(cap,drawer,p,reverse,stageHeight);
        Optic.Contour(shape);
        double v=Clamp((p-.27)/.6,0,1);
        panel.Opacity=v*v*(3-2*v);
        panel.IsHitTestVisible=p>.65;
        if(p<1){
            var clip=shape.Clone();
            var transform=new TransformGroup();
            if(reverse)transform.Children.Add(new ScaleTransform(1,-1,0,stageHeight*.5));
            transform.Children.Add(new TranslateTransform(-panel.Margin.Left-shift.X,-panel.Margin.Top-shift.Y));
            clip.Transform=transform;clip.Freeze();
            panel.Clip=clip;
        }else panel.Clip=null;
    }
    void Advance(object? sender,EventArgs e)
    {
        if(attached==null)return;
        var now=((RenderingEventArgs)e).RenderingTime;
        double dt=lastFrame.HasValue?Clamp((now-lastFrame.Value).TotalMilliseconds,0,28):8;
        lastFrame=now;
        if(dt==0)return;
        double next=Clamp(amount+dt*(leaving?-1d/225:1d/365),0,1);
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
