using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Markup;
using System.Globalization;

namespace Orbit {
    internal partial class Shell:Window {
        const string White="#F3F6FC",Dim="#A3AEBF",Soft="#79869B",Cyan="#64E6FF",Violet="#B9A0FF",
            Bg="#0C0F15",Surface="#151A23",Light="#202835",Line="#293340",Green="#76E4B0",Gold="#FFCB82";
        static Dictionary<string,Brush> brushes=new Dictionary<string,Brush>();
        static Brush Ink(string c){
            Brush b;
            if(!brushes.TryGetValue(c,out b)){b=(SolidColorBrush)new BrushConverter().ConvertFrom(c); b.Freeze();if(brushes.Count<350)brushes.Add(c,b);}
            return b;
        }
        static string Hex(int c){return "#"+(c&0xffffff).ToString("X6");}
        static T Put<T>(Canvas p,T x,double left,double top,double w=Double.NaN,double h=Double.NaN)where T:FrameworkElement{
            Canvas.SetLeft(x,left);Canvas.SetTop(x,top);
            if(!Double.IsNaN(w))x.Width=w;if(!Double.IsNaN(h))x.Height=h;
            p.Children.Add(x);return x;
        }
        static Border Box(Canvas p,double x,double y,double w,double h,string fill=Surface,double radius=8,string stroke=null){
            return Put(p,new Border{Background=Ink(fill),CornerRadius=new CornerRadius(radius),BorderThickness=new Thickness(stroke==null?0:1),BorderBrush=stroke==null?null:Ink(stroke)},x,y,w,h);
        }
        static TextBlock Text(Canvas p,string value,double x,double y,double size=14,string color=White,bool bold=false,double width=Double.NaN){
            return Put(p,new TextBlock{Text=value,FontFamily=new FontFamily("Segoe UI"),Foreground=Ink(color),FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
              TextWrapping=Double.IsNaN(width)?TextWrapping.NoWrap:TextWrapping.Wrap},x,y,width);
        }
        static TextBlock Center(Canvas p,string t,double x,double y,double w,double size=14,string c=White,bool bold=false){
            var b=Text(p,t,x,y,size,c,bold,w);b.TextAlignment=TextAlignment.Center;return b;
        }
        static new TextBlock Icon(Canvas p,string glyph,double x,double y,double size,string c){
            var t=Text(p,glyph,x,y,size,c);t.FontFamily=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");return t;
        }
        static readonly ControlTemplate ButtonStyle=(ControlTemplate)XamlReader.Parse(
          @"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>
            <Border x:Name='rim' Background='{TemplateBinding Background}' CornerRadius='5' BorderThickness='1' BorderBrush='{TemplateBinding BorderBrush}'>
            <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border>
            <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='rim' Property='BorderBrush' Value='#64E6FF'/><Setter Property='Opacity' Value='0.86'/></Trigger>
            <Trigger Property='IsPressed' Value='True'><Setter Property='Opacity' Value='0.65'/></Trigger>
            <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.38'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");
        static Button ButtonAt(Canvas p,string title,double x,double y,double w,double h,Action fn,bool primary=false,bool selected=false,double size=14){
            var b=Put(p,new Button{Content=title,Template=ButtonStyle,Cursor=Cursors.Hand,FontSize=size,FontWeight=FontWeights.SemiBold,
                Foreground=Ink(primary?"#071016":selected?Cyan:White),Background=Ink(primary?Cyan:selected?"#13313F":Light),
                BorderBrush=Ink(selected?Cyan:"Transparent")},x,y,w,h);
            b.Click+=(s,e)=>{try{fn();}catch(Exception ex){MessageBox.Show(ex.Message,"Orbit");}};
            return b;
        }
        static readonly ControlTemplate TrackStyle=(ControlTemplate)XamlReader.Parse(
          @"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Slider'>
            <Track x:Name='PART_Track' Height='18'>
            <Track.DecreaseRepeatButton><RepeatButton Command='Slider.DecreaseLarge' IsTabStop='False'><RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'><Border Height='4' CornerRadius='2' Background='#64E6FF'/></Border></ControlTemplate></RepeatButton.Template></RepeatButton></Track.DecreaseRepeatButton>
            <Track.Thumb><Thumb Width='14'><Thumb.Template><ControlTemplate TargetType='Thumb'><Ellipse Width='14' Height='14' Fill='White'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
            <Track.IncreaseRepeatButton><RepeatButton Command='Slider.IncreaseLarge' IsTabStop='False'><RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'><Border Height='4' CornerRadius='2' Background='#364252'/></Border></ControlTemplate></RepeatButton.Template></RepeatButton></Track.IncreaseRepeatButton>
            </Track></ControlTemplate>");
        static Slider Rail(Canvas p,double x,double y,double w,int min,int max,int initial,Action<int> change){
            var b=Put(p,new Slider{Minimum=min,Maximum=max,Value=initial,IsMoveToPointEnabled=true,IsSnapToTickEnabled=true,TickFrequency=1,Template=TrackStyle,Cursor=Cursors.Hand},x,y,w,26);
            b.ValueChanged+=(s,e)=>change((int)b.Value);return b;
        }
        static Path Shape(Canvas p,string data,string fill,string outline=null,double width=1){
            return Put(p,new Path{Data=Geometry.Parse(data),Fill=fill==null?null:Ink(fill),Stroke=outline==null?null:Ink(outline),StrokeThickness=width},0,0);
        }
        static void Laptop(Canvas target,int key){
            var p=Put(target,new Canvas(),408,182,404,310);
            var aura=Box(p,-80,-72,564,448,"Transparent",0);
            aura.Background=new RadialGradientBrush(Color.FromArgb(90,42,114,158),Color.FromArgb(0,23,65,110));
            Box(p,43,10,318,200,"#090B10",10,"#506073");
            var display=Box(p,49,17,306,185,"#081121",5);
            display.Background=new LinearGradientBrush(Color.FromRgb(5,15,28),Color.FromRgb(20,28,65),35);
            var stars=Put(p,new Canvas{ClipToBounds=true},49,17,306,185);
            var random=new Random(14);
            for(int j=0;j<84;j++){
                var star=Box(stars,random.Next(305),random.Next(183),1.3,1.3,White,1);star.Opacity=random.NextDouble()*.7;
            }
            var glow=Box(stars,12,8,285,174,"Transparent");
            glow.Background=new RadialGradientBrush(Color.FromArgb(180,78,80,198),Color.FromArgb(0,34,53,104));
            for(int i=0;i<30;i++){
                var orbit=Put(stars,new Ellipse{Stroke=new LinearGradientBrush(Color.FromRgb(60,219,255),Color.FromRgb(143,94,255),55),
                    StrokeThickness=i==0?2:1,Opacity=1.0-i/33.0,RenderTransformOrigin=new Point(.5,.5),RenderTransform=new RotateTransform(-29+i*.9)},29-i*1.35,60-i*1.6,248+2.7*i,68+3.2*i);
            }
            Box(stars,100,40,106,106,"#101B32",53,Cyan).Background=new LinearGradientBrush(Color.FromRgb(39,118,163),Color.FromRgb(14,16,39),72);
            Shape(stars,"M 33,151 Q 60,176 195,89 Q 289,25 253,31 C 308,20 180,126 87,154 Q 40,172 33,151","#A6F3FF");
            Box(p,200,12,3,3,"#55738A",2);
            Shape(p,"M43,210 L361,210 395,276 9,276Z","#202735","#48505D");
            Shape(p,"M9,276 L395,276 383,282 21,282Z","#39424D");
            Shape(p,"M44,215 L360,215 374,249 30,249Z","#080C12");
            for(int r=0;r<6;r++)for(int j=0;j<16;j++){
                var cap=Box(p,46-r*2+j*(19.6+r*.27),217+5.2*r,17+r*.25,3.5,Hex(key),1);
                cap.Opacity=.45+.5*Math.Sin((j+2)*.14);
            }
            Shape(p,"M155,253 L249,253 252,272 152,272Z","#161D25",Hex(key),1);
            Shape(p,"M82,282 L322,282",null,Hex(key),1.5);
        }
        static TextBlock Gauge(Canvas p,double x,double y,string tint,out Path arc){
            for(int i=0;i<=50;i++){
                double a=(140+i*5.2)*Math.PI/180;
                double radius=i%5==0?101:98;
                Put(p,new Line{X1=x+93*Math.Cos(a),Y1=y+93*Math.Sin(a),X2=x+radius*Math.Cos(a),Y2=y+radius*Math.Sin(a),
                    Stroke=Ink(i%5==0?Dim:Line),StrokeThickness=1.4},0,0);
            }
            var ring=Put(p,new Path{Data=Arc(100),Stroke=Ink("#273140"),StrokeThickness=9,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round},x,y);
            arc=Put(p,new Path{Stroke=Ink(tint),StrokeThickness=9,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round},x,y);
            Center(p,"UTILIZATION",x-65,y+20,130,11,Dim,true);
            return Center(p,"—",x-90,y-45,180,42,White,true);
        }
        static Geometry Arc(int percent){
            if(percent<=0)return Geometry.Empty;
            double a=140*Math.PI/180, b=a+percent*2.6*Math.PI/180;
            var g=new StreamGeometry();
            using(var ctx=g.Open()){
                ctx.BeginFigure(new Point(82*Math.Cos(a),82*Math.Sin(a)),false,false);
                ctx.ArcTo(new Point(82*Math.Cos(b),82*Math.Sin(b)),new Size(82,82),0,b-a>Math.PI,SweepDirection.Clockwise,true,false);
            }
            g.Freeze();return g;
        }
    }
}
