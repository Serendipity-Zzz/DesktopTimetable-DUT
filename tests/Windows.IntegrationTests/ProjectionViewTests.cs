using System.IO;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DlutTimetable.Domain;
using DlutTimetable.Infrastructure;
using DlutTimetable.Windows;

namespace DlutTimetable.Windows.IntegrationTests;

public sealed class ProjectionViewTests
{
    private sealed class Clock(DateTimeOffset now):TimeProvider
    {
        public DateTimeOffset Now=now;
        public override DateTimeOffset GetUtcNow()=>Now;
        public override ITimer CreateTimer(TimerCallback callback,object? state,TimeSpan dueTime,TimeSpan period)=>throw new InvalidOperationException("View must not start a polling timer.");
    }
    private static string Root()
    {
        var root=new DirectoryInfo(AppContext.BaseDirectory);
        while(root is not null && !File.Exists(Path.Combine(root.FullName,"DlutTimetable.slnx")))root=root.Parent;
        return root?.FullName??throw new InvalidOperationException("Repository missing");
    }
    private static void Sta(Action action)
    {
        Exception? error=null;var thread=new Thread(()=>{try{action();}catch(Exception ex){error=ex;}});
        thread.SetApartmentState(ApartmentState.STA);thread.Start();thread.Join();
        if(error is not null)ExceptionDispatchInfo.Capture(error).Throw();
    }
    private static CurrentDataset Source()=>DatasetJson.Parse(File.ReadAllBytes(Path.Combine(Root(),"fixtures/dlut/synthetic-term.json"))).Value;
    [Fact]
    public void HeaderDragUsesEmptyPaginationSpaceButPreservesVisiblePageButtons()=>Sta(()=>
    {
        var view=new TimetableView();
        Assert.True(view.CanDragHeader(new(550,18)));
        Assert.True(view.CanDragHeader(new(615,18)));
        view.SetDataset(ValidatedDataset.Create(Source()));
        Assert.False(view.CanDragHeader(new(550,18)));
        Assert.False(view.CanDragHeader(new(615,18)));
        Assert.True(view.CanDragHeader(new(520,18)));
        Assert.True(view.CanDragHeader(new(640,18)));
        Assert.False(view.CanDragHeader(new(640,44)));
    });
    [Fact]
    public void StartupUsesCurrentShanghaiWeekAndManualBrowsingLastsUntilNextWeek()=>Sta(()=>
    {
        var clock=new Clock(new(2026,9,6,15,59,0,TimeSpan.Zero));
        var view=new TimetableView(clock);view.SetDataset(ValidatedDataset.Create(Source()));
        Assert.Equal(1,view.Week);
        view.SetWeek(5);view.RefreshClock();Assert.Equal(5,view.Week);
        var saved=new List<int>();view.WeekChanged+=saved.Add;
        clock.Now=new(2026,9,6,16,0,0,TimeSpan.Zero);view.RefreshClock();
        Assert.Equal(2,view.Week);Assert.Equal([2],saved);
        view.RefreshClock();Assert.Equal([2],saved);
    });
    [Fact]
    public void ClockRefreshCatchesSleepAndBackwardsClockChanges()=>Sta(()=>
    {
        var clock=new Clock(new(2026,9,1,8,0,0,TimeSpan.FromHours(8)));
        var source=Source();
        var meeting=source.Meetings[0] with{Weeks=[4]};
        var view=new TimetableView(clock);view.SetDataset(ValidatedDataset.Create(source with{Meetings=[meeting]}));
        clock.Now=clock.Now.AddDays(21);view.RefreshClock();
        Assert.Equal(4,view.Week);Assert.Contains("本周有课",AutomationProperties.GetItemStatus(view));
        clock.Now=clock.Now.AddDays(-14);view.RefreshClock();
        Assert.Equal(2,view.Week);Assert.Contains("本周无课",AutomationProperties.GetItemStatus(view));
    });
    [Fact]
    public void CurrentWeekUsesLocalCalendarAndClampsOutsideTerm()=>Sta(()=>
    {
        var source=Source();var clock=new Clock(new(2026,9,8,8,0,0,TimeSpan.FromHours(8)));
        var calendar=new CalendarAdjustment(source.AccountId,source.Term.Id,source.Term.FirstTeachingMonday.AddDays(-7),source.Term.WeekCount,source.Periods);
        var view=new TimetableView(clock);view.SetDataset(ValidatedDataset.Create(source),calendar:calendar);
        Assert.Equal(3,view.Week);
        clock.Now=new(2026,8,1,8,0,0,TimeSpan.FromHours(8));view.ReturnToCurrentWeek();
        Assert.Equal(1,view.Week);Assert.Contains("今日不在学期内",AutomationProperties.GetItemStatus(view));
        clock.Now=new(2027,2,1,8,0,0,TimeSpan.FromHours(8));view.RefreshClock();
        Assert.Equal(source.Term.WeekCount,view.Week);
        view.SetDataset(null);view.RefreshClock();view.ReturnToCurrentWeek();
        Assert.Equal("尚无课表",AutomationProperties.GetName(view));
    });
    [Fact]
    public void AccessibleTodayActionReturnsImmediatelyAndHonorsInteractionState()=>Sta(()=>
    {
        var clock=new Clock(new(2026,11,10,8,0,0,TimeSpan.FromHours(8)));
        var view=new TimetableView(clock);view.SetDataset(ValidatedDataset.Create(Source()),2);
        var peer=UIElementAutomationPeer.CreatePeerForElement(view)!;
        var action=Assert.IsAssignableFrom<IInvokeProvider>(peer.GetPattern(PatternInterface.Invoke));
        Assert.Throws<InvalidOperationException>(()=>action.Invoke());
        view.Interactive=true;var saved=new List<int>();view.WeekChanged+=saved.Add;
        action.Invoke();Assert.Equal(11,view.Week);Assert.Equal([11],saved);
        action.Invoke();Assert.Equal([11],saved);
        view.IsEnabled=false;Assert.Throws<ElementNotEnabledException>(()=>action.Invoke());
    });
    [Fact]
    public void AccessibleWeekSelectionHonorsLockAndTermBounds()=>Sta(()=>
    {
        var view=new TimetableView();view.SetDataset(ValidatedDataset.Create(Source()),1);
        var peer=UIElementAutomationPeer.CreatePeerForElement(view)!;
        var range=Assert.IsAssignableFrom<IRangeValueProvider>(peer.GetPattern(PatternInterface.RangeValue));
        Assert.True(range.IsReadOnly);Assert.Throws<InvalidOperationException>(()=>range.SetValue(2));
        view.Interactive=true;range.SetValue(2);Assert.Equal(2,view.Week);
        Assert.Equal(2,range.Value);Assert.False(range.IsReadOnly);
        Assert.Throws<ArgumentOutOfRangeException>(()=>range.SetValue(1.5));
        Assert.Throws<ArgumentOutOfRangeException>(()=>range.SetValue(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(()=>range.SetValue(range.Maximum+1));
        view.IsEnabled=false;Assert.Throws<ElementNotEnabledException>(()=>range.SetValue(1));
        view.IsEnabled=true;view.SetDataset(null);Assert.True(range.IsReadOnly);
    });
    [Fact]
    public void ClampedWeekClicksDoNotSaveAgainButStillRefreshTodaysStatus()=>Sta(()=>
    {
        var source=Source();var meeting=source.Meetings[0] with{Weekday=2,Weeks=[1],PeriodStart=1,PeriodEnd=2};
        var start=new DateTimeOffset(new DateTime(2026,9,1).Add(source.Periods[0].Start.ToTimeSpan()),TimeSpan.FromHours(8));
        var clock=new Clock(start.AddMinutes(-1));var view=new TimetableView(clock);
        view.SetDataset(ValidatedDataset.Create(source with{Meetings=[meeting]}),1);
        var saved=new List<int>();view.WeekChanged+=saved.Add;
        Assert.Contains("下一节",AutomationProperties.GetItemStatus(view));
        clock.Now=start;view.SetWeek(0);view.SetWeek(1);
        Assert.Empty(saved);Assert.Equal(1,view.Week);
        Assert.Contains("进行中",AutomationProperties.GetItemStatus(view));
        view.SetWeek(int.MaxValue);view.SetWeek(int.MaxValue);
        Assert.Equal([source.Term.WeekCount],saved);
    });
    [Fact]
    public void MinuteRefreshPreservesDrawingUntilCourseBoundaryOrDateChanges()=>Sta(()=>
    {
        var source=Source();var meeting=source.Meetings[0] with{Weekday=2,Weeks=[1],PeriodStart=1,PeriodEnd=2};
        var start=new DateTimeOffset(new DateTime(2026,9,1).Add(source.Periods[0].Start.ToTimeSpan()),TimeSpan.FromHours(8));
        var clock=new Clock(start.AddMinutes(-2));var view=new TimetableView(clock);
        view.SetDataset(ValidatedDataset.Create(source with{Meetings=[meeting]}),1);
        void Render()
        {
            view.Measure(new(780,468));view.Arrange(new(0,0,780,468));view.UpdateLayout();
            new RenderTargetBitmap(780,468,96,96,PixelFormats.Pbgra32).Render(view);
        }
        Render();var initial=view.RenderCount;
        clock.Now=start.AddMinutes(-1);view.RefreshClock();Render();
        Assert.Equal(initial,view.RenderCount);
        clock.Now=start;view.RefreshClock();Render();
        Assert.True(view.RenderCount>initial);Assert.Contains("进行中",AutomationProperties.GetItemStatus(view));
        var started=view.RenderCount;
        clock.Now=start.AddMinutes(-1);view.RefreshClock();Render();
        Assert.True(view.RenderCount>started);Assert.Contains("下一节",AutomationProperties.GetItemStatus(view));
        clock.Now=start;view.RefreshClock();Render();
        Assert.Contains("进行中",AutomationProperties.GetItemStatus(view));
        var active=view.RenderCount;clock.Now=start.AddDays(1);view.RefreshClock();Render();
        Assert.True(view.RenderCount>active);Assert.Contains("今日无课",AutomationProperties.GetItemStatus(view));
    });
    [Fact]
    public void BrowsingAnotherWeekDoesNotChangeTodaysFinishedStatus()=>Sta(()=>
    {
        var source=Source();var meeting=source.Meetings[0] with{Weekday=2,Weeks=[1],PeriodStart=1,PeriodEnd=2};
        var data=ValidatedDataset.Create(source with{Meetings=[meeting]});
        var clock=new Clock(new(2026,9,1,23,0,0,TimeSpan.FromHours(8)));var view=new TimetableView(clock);
        view.SetDataset(data,1);Assert.Contains("今日课程已结束",AutomationProperties.GetItemStatus(view));
        view.SetWeek(2);
        Assert.Contains("本周无课",AutomationProperties.GetItemStatus(view));
        Assert.Contains("今日课程已结束",AutomationProperties.GetItemStatus(view));
        clock.Now=new(2026,9,2,8,0,0,TimeSpan.FromHours(8));view.RefreshClock();
        Assert.Contains("今日无课",AutomationProperties.GetItemStatus(view));
    });
    [Fact]
    public void UnknownAndConfirmedEmptyWeeksRenderDifferentStatusWithoutPolling()=>Sta(()=>
    {
        var source=Source();var clock=new Clock(new(2026,9,8,8,0,0,TimeSpan.FromHours(8)));
        var view=new TimetableView(clock);view.SetDataset(ValidatedDataset.Create(source with{Coverage=new("WEEK",[2]),Meetings=[],VerifiedEmpty=true}),2);
        var directory=Path.Combine(Root(),"artifacts/projection-stage");Directory.CreateDirectory(directory);
        void Render(string name)
        {
            view.Measure(new(780,468));view.Arrange(new(0,0,780,468));view.UpdateLayout();
            var bitmap=new RenderTargetBitmap(780,468,96,96,PixelFormats.Pbgra32);bitmap.Render(view);
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using var file=File.Create(Path.Combine(directory,name+".png"));encoder.Save(file);
        }
        Assert.Contains("本周无课",AutomationProperties.GetItemStatus(view));Render("empty-week");
        view.SetWeek(1);Assert.Contains("本周数据未获取",AutomationProperties.GetItemStatus(view));Render("unfetched-week");
        Assert.Contains("今日无课",AutomationProperties.GetItemStatus(view));
    });
}
