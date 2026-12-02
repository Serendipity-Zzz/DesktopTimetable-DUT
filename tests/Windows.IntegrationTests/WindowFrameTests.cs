using System.IO;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DlutTimetable.Windows.IntegrationTests;

public sealed class WindowFrameTests
{
    [Fact]
    public void NativeWindowsShareIconWithinDispatcherAndOpenOnOtherDispatchers()
    {
        ImageSource? first=null;
        OnSta(()=>
        {
            var window=CreateWindow();
            WindowFrame.Apply(window);first=window.Icon;
            Assert.NotNull(first);Assert.True(first.IsFrozen);window.Show();window.Close();
            var next=CreateWindow();WindowFrame.Apply(next);
            Assert.Same(first,next.Icon);next.Show();next.Close();
        });
        using var exclusive=File.Open(Path.Combine(AppContext.BaseDirectory,"Assets","DlutTimetable.ico"),FileMode.Open,FileAccess.Read,FileShare.None);
        OnSta(()=>
        {
            var window=CreateWindow();
            WindowFrame.Apply(window);Assert.NotSame(first,window.Icon);window.Show();
            var frame=Assert.IsAssignableFrom<BitmapSource>(window.Icon);
            var stride=(frame.PixelWidth*frame.Format.BitsPerPixel+7)/8;
            var pixels=new byte[stride*frame.PixelHeight];frame.CopyPixels(pixels,stride,0);
            Assert.Contains(pixels,value=>value!=0);
            window.Close();
        });
    }
    [Fact]
    public void FixedWindowCaptionsHaveCenteredSymbolsWithMatchingRoundedStrokes()=>OnSta(()=>
    {
        var window=CreateWindow();
        window.Width=400;window.Height=220;window.ResizeMode=ResizeMode.CanMinimize;
        WindowFrame.Apply(window);
        try
        {
            window.Show();window.UpdateLayout();
            var buttons=VisualDescendants(window).OfType<Button>().ToArray();
            Assert.Equal(["最小化","关闭"],buttons.Select(AutomationProperties.GetName));
            foreach(var button in buttons)
            {
                var icon=Assert.IsType<System.Windows.Shapes.Path>(button.Content);
                var center=icon.TranslatePoint(new Point(8,8),button);
                Assert.Equal(button.ActualWidth/2,center.X,3);
                Assert.Equal(button.ActualHeight/2,center.Y,3);
                Assert.Equal(9,icon.RenderedGeometry.Bounds.Width,3);
                Assert.Equal(1.4,icon.StrokeThickness,3);
                Assert.Equal(PenLineCap.Round,icon.StrokeStartLineCap);
                Assert.Equal(PenLineCap.Round,icon.StrokeEndLineCap);
            }
        }
        finally {window.Close();}
    });
    private static IEnumerable<DependencyObject> VisualDescendants(DependencyObject visual)
    {
        for(var i=0;i<VisualTreeHelper.GetChildrenCount(visual);i++)
        {
            var child=VisualTreeHelper.GetChild(visual,i);
            yield return child;
            foreach(var descendant in VisualDescendants(child))yield return descendant;
        }
    }
    private static void OnSta(Action action)
    {
        Exception? error=null;
        var thread=new Thread(()=>{try{action();}catch(Exception ex){error=ex;}});
        thread.SetApartmentState(ApartmentState.STA);thread.Start();thread.Join();
        if(error is not null)ExceptionDispatchInfo.Capture(error).Throw();
    }
    private static Window CreateWindow()=>new()
    {
        Content=new TextBlock{Text="Synthetic icon check"},
        Left=-5000,Top=-5000,ShowActivated=false,ShowInTaskbar=false
    };
}
