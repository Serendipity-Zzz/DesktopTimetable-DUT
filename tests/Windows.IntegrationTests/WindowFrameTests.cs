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
    public void IconCanBeReusedAcrossDispatchersAfterWindowClosesWithoutHoldingFileOpen()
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
            var window=new Window{Content=new TextBlock{Text="Synthetic icon check"}};
            WindowFrame.Apply(window);first=window.Icon;
            Assert.NotNull(first);Assert.True(first.IsFrozen);window.Close();
        });
        OnSta(()=>
        {
            var window=new Window{Content=new TextBlock{Text="Second dispatcher"}};
            WindowFrame.Apply(window);Assert.Same(first,window.Icon);
            var frame=Assert.IsAssignableFrom<BitmapSource>(window.Icon);
            var stride=(frame.PixelWidth*frame.Format.BitsPerPixel+7)/8;
            var pixels=new byte[stride*frame.PixelHeight];frame.CopyPixels(pixels,stride,0);
            Assert.Contains(pixels,value=>value!=0);
            using var exclusive=File.Open(Path.Combine(AppContext.BaseDirectory,"Assets","DlutTimetable.ico"),FileMode.Open,FileAccess.Read,FileShare.None);
            window.Close();
        });
    }
}
