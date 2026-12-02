using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;

namespace DlutTimetable.Windows;

public static class WindowFrame
{
    // WPF opens the decoder again to select native icon sizes when showing a window.
    // Share its frames within each dispatcher and allow short-lived dispatchers to collect.
    private sealed class DispatcherIcon
    {
        internal readonly BitmapFrame? Frame=LoadIcon();
    }
    private static readonly Lazy<byte[]?> iconFile=new(() =>
    {
        var path=Path.Combine(AppContext.BaseDirectory,"Assets","DlutTimetable.ico");
        return File.Exists(path)?File.ReadAllBytes(path):null;
    });
    private static readonly ConditionalWeakTable<Dispatcher,DispatcherIcon> applicationIcons=new();
    private static BitmapFrame? LoadIcon()
    {
        if(iconFile.Value is not {} bytes)return null;
        using var stream=new MemoryStream(bytes,writable:false);
        var decoder=new IconBitmapDecoder(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
        foreach(var frame in decoder.Frames)frame.Freeze();
        return decoder.Frames[0];
    }
    public static void Apply(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (window.Content is not UIElement content) return;

        if(applicationIcons.GetValue(window.Dispatcher,static _=>new()).Frame is {} icon)window.Icon=icon;

        window.Content = null;
        window.WindowStyle = WindowStyle.None;
        WindowChrome.SetWindowChrome(window,new WindowChrome
        {
            CaptionHeight=0,
            CornerRadius=new(10),
            GlassFrameThickness=new Thickness(0),
            ResizeBorderThickness=new Thickness(6),
            UseAeroCaptionButtons=false
        });

        var header=new SolidColorBrush(Color.FromRgb(226,233,243));header.Freeze();
        var frame=new SolidColorBrush(Color.FromRgb(155,183,216));frame.Freeze();
        var root=new Grid();
        var border=new Border{Background=Brushes.White,BorderBrush=frame,BorderThickness=new(1),CornerRadius=new(10),ClipToBounds=true};
        var contentGrid=new Grid();contentGrid.RowDefinitions.Add(new(){Height=GridLength.Auto});contentGrid.RowDefinitions.Add(new(){Height=new GridLength(1,GridUnitType.Star)});
        var titleBar=new Grid{Height=40,Background=header};
        titleBar.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});
        titleBar.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
        var title=new TextBlock{Text=window.Title,FontFamily=new("Segoe UI, Microsoft YaHei UI"),FontSize=13,FontWeight=FontWeights.Medium,
            Foreground=new SolidColorBrush(Color.FromRgb(41,58,78)),VerticalAlignment=VerticalAlignment.Center,Margin=new(14,0,8,0)};
        titleBar.Children.Add(title);
        WindowChrome.SetIsHitTestVisibleInChrome(title,true);
        var chromeButtons=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Stretch};
        Grid.SetColumn(chromeButtons,1);titleBar.Children.Add(chromeButtons);
        chromeButtons.Children.Add(Button("M3.5,8 H12.5","最小化",(_,_)=>SystemCommands.MinimizeWindow(window)));
        var canMaximize=window.ResizeMode is ResizeMode.CanResize or ResizeMode.CanResizeWithGrip;
        if(canMaximize)chromeButtons.Children.Add(Button("M4,4 H12 V12 H4 Z","最大化或还原",(_,_)=>ToggleMaximized()));
        chromeButtons.Children.Add(Button("M3.5,3.5 L12.5,12.5 M12.5,3.5 L3.5,12.5","关闭",(_,_)=>SystemCommands.CloseWindow(window),close:true));
        titleBar.MouseLeftButtonDown+=(_,e)=>
        {
            if(e.ClickCount==2)
            {
                if(canMaximize)ToggleMaximized();
            }
            else if(e.ButtonState==System.Windows.Input.MouseButtonState.Pressed)window.DragMove();
        };
        Grid.SetRow(titleBar,0);contentGrid.Children.Add(titleBar);
        Grid.SetRow(content,1);contentGrid.Children.Add(content);
        border.Child=contentGrid;root.Children.Add(border);
        window.Content=root;

        void ToggleMaximized()
        {
            if(window.WindowState==WindowState.Maximized)SystemCommands.RestoreWindow(window);
            else SystemCommands.MaximizeWindow(window);
        }

        Button Button(string glyph,string help,RoutedEventHandler click,bool close=false)
        {
            var icon=new System.Windows.Shapes.Path
            {
                Width=16,Height=16,Data=Geometry.Parse(glyph),Stretch=Stretch.None,IsHitTestVisible=false,
                Stroke=new SolidColorBrush(close?Color.FromRgb(78,61,67):Color.FromRgb(55,69,88)),StrokeThickness=1.4,
                StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round
            };
            var button=new Button{Content=icon,Width=44,Padding=new(0),BorderThickness=new(0),Background=Brushes.Transparent,
                Template=captionButtonTemplate??=CreateCaptionButtonTemplate(),ToolTip=help,Focusable=false};
            AutomationProperties.SetName(button,help);
            WindowChrome.SetIsHitTestVisibleInChrome(button,true);
            button.Click+=click;
            button.MouseEnter+=(_,_)=>button.Background=new SolidColorBrush(Color.FromArgb(close?(byte)225:(byte)38,close?(byte)215:(byte)90,close?(byte)72:(byte)130,close?(byte)78:(byte)176));
            button.MouseLeave+=(_,_)=>button.Background=Brushes.Transparent;
            return button;
        }
    }
    [ThreadStatic] private static ControlTemplate? captionButtonTemplate;

    private static ControlTemplate CreateCaptionButtonTemplate()
    {
        // The settings page has its own button style. Caption symbols need a
        // dedicated presenter to stay centered in every window that uses the frame.
        var body=new FrameworkElementFactory(typeof(Border));
        body.SetValue(Border.CornerRadiusProperty,new CornerRadius(5));
        body.SetBinding(Border.BackgroundProperty,new Binding(nameof(Control.Background)){RelativeSource=new(RelativeSourceMode.TemplatedParent)});
        var icon=new FrameworkElementFactory(typeof(ContentPresenter));
        icon.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Center);
        icon.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
        body.AppendChild(icon);
        var template=new ControlTemplate(typeof(Button)){VisualTree=body};
        template.Seal();
        return template;
    }
}
