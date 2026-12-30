using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Skydive;

// One light-catching cursor per row, independent of button zoom and hit testing.
internal sealed class RowGlide : Adorner
{
    static readonly DependencyProperty CursorKey=DependencyProperty.RegisterAttached("RowCursor",typeof(RowGlide),typeof(RowGlide));
    static readonly DependencyProperty BoundsKey=DependencyProperty.Register("LensBounds",typeof(Rect),typeof(RowGlide),
        new FrameworkPropertyMetadata(Rect.Empty,FrameworkPropertyMetadataOptions.AffectsRender));
    static readonly Brush light=Paint.Mix(90,(0,"36FFFFFF"),(.32,"13FFFFFF"),(.79,"0CFFFFFF"),(1,"25FFFFFF"));
    static readonly Pen edge=new(Paint.Mix(118,(0,"ABFFFFFF"),(.34,"3EFFFFFF"),(.62,"22FFFFFF"),(1,"8AFFFFFF")),1);
    readonly AdornerLayer layer;
    internal Rect Current=>(Rect)GetValue(BoundsKey);
    internal Rect Destination{get;private set;}=Rect.Empty;

    RowGlide(Panel host,AdornerLayer owner):base(host)
    {
        layer=owner;IsHitTestVisible=false;Focusable=false;
        host.Unloaded+=UnloadedRow;
    }
    void UnloadedRow(object sender,RoutedEventArgs e)=>Clear((Panel)sender);
    internal static void Clear(Panel host)
    {
        if(host.GetValue(CursorKey) is not RowGlide glide)return;
        host.Unloaded-=glide.UnloadedRow;
        host.ClearValue(CursorKey);
        glide.BeginAnimation(BoundsKey,null);
        glide.BeginAnimation(OpacityProperty,null);
        glide.layer.Remove(glide);
    }
    internal static void Attach(Window window)
    {
        window.AddHandler(Mouse.PreviewMouseDownEvent,new MouseButtonEventHandler((_,e)=>{
            if(e.ChangedButton is MouseButton.Left or MouseButton.Right)Pick(e.OriginalSource);
        }),true);
        window.AddHandler(Keyboard.PreviewKeyDownEvent,new KeyEventHandler((_,e)=>{
            if(!e.IsRepeat&&e.Key is Key.Enter or Key.Space)Pick(e.OriginalSource);
        }),true);
    }
    static void Pick(object original)
    {
        for(var item=original as DependencyObject;item is Visual;item=VisualTreeHelper.GetParent(item))
            if(item is ButtonBase button){Follow(button);return;}
    }
    internal static RowGlide? Follow(ButtonBase button)
    {
        if(!button.IsEnabled||!button.IsVisible||button.ActualWidth<12||button.ActualHeight<12||
           VisualTreeHelper.GetParent(button) is not Panel row||row.Name=="TabRow")return null;
        if(row is StackPanel stack&&stack.Orientation!=Orientation.Horizontal)return null;
        var pos=VisualTreeHelper.GetOffset(button);
        double y=pos.Y+button.ActualHeight/2;
        if(!row.Children.OfType<ButtonBase>().Any(other=>other!=button&&other.IsVisible&&
            Math.Abs(VisualTreeHelper.GetOffset(other).Y+other.ActualHeight/2-y)<5))return null;
        if(row.GetValue(CursorKey) is not RowGlide cursor){
            var owner=AdornerLayer.GetAdornerLayer(row);
            if(owner==null)return null;
            cursor=new RowGlide(row,owner);row.SetValue(CursorKey,cursor);owner.Add(cursor);
        }
        var bounds=new Rect(pos.X+1.5,pos.Y+1.5,button.ActualWidth-3,button.ActualHeight-3);
        cursor.Glide(bounds);
        return cursor;
    }

    void Glide(Rect to)
    {
        Rect from=Current;
        bool travel=!from.IsEmpty&&!Motion.CalmNow&&Math.Abs(from.Top+from.Height*.5-to.Top-to.Height*.5)<5;
        double alpha=from.IsEmpty?0:Opacity;
        Destination=to;
        SetValue(BoundsKey,to);
        if(travel&&from!=to){
            double dx=to.Left-from.Left,stretch=Math.Min(Math.Min(from.Width,to.Width)*.48,Math.Abs(dx)*.24);
            double width=(from.Width+to.Width)/2+stretch;
            double height=(from.Height+to.Height)/2;
            var middle=new Rect((from.Left+to.Left-stretch)/2,(from.Top+to.Top)/2+1,width,height-2);
            var settle=new Rect(to.Left+Math.Sign(dx)*1.5,to.Top,to.Width,to.Height);
            var motion=new RectAnimationUsingKeyFrames{FillBehavior=FillBehavior.Stop};
            void Frame(Rect bounds,int ms)=>motion.KeyFrames.Add(new SplineRectKeyFrame(bounds,
                TimeSpan.FromMilliseconds(ms),new KeySpline(.24,.54,.35,1)));
            Frame(from,0);Frame(middle,103);Frame(settle,216);Frame(to,305);
            BeginAnimation(BoundsKey,motion);
        }else BeginAnimation(BoundsKey,null);
        // Action buttons aren't persistent choices. Keep the last location so a
        // later click can travel from it, then return to an unobstructed icon.
        var fade=new DoubleAnimationUsingKeyFrames();
        void Alpha(double value,int ms)=>fade.KeyFrames.Add(new LinearDoubleKeyFrame(value,TimeSpan.FromMilliseconds(ms)));
        Alpha(Motion.CalmNow?1:alpha,0);Alpha(1,80);Alpha(1,670);Alpha(0,Motion.CalmNow?671:950);
        BeginAnimation(OpacityProperty,fade);
    }
    protected override void OnRender(DrawingContext dc)
    {
        Rect rect=Current;
        if(rect.IsEmpty)return;
        double radius=Math.Min(16,Math.Min(rect.Width,rect.Height)*.43);
        dc.DrawRoundedRectangle(light,edge,rect,radius,radius);
    }
}
