using System.IO;
using System.Runtime.ExceptionServices;
using System.Windows;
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
        void OnSta(Action action)
        {
            Exception? error=null;
            var thread=new Thread(()=>{try{action();}catch(Exception ex){error=ex;}});
            thread.SetApartmentState(ApartmentState.STA);thread.Start();thread.Join();
            if(error is not null)ExceptionDispatchInfo.Capture(error).Throw();
        }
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
    private static Window CreateWindow()=>new()
    {
        Content=new TextBlock{Text="Synthetic icon check"},
        Left=-5000,Top=-5000,ShowActivated=false,ShowInTaskbar=false
    };
}
