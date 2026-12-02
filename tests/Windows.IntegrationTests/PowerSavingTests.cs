using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using DlutTimetable.Application;
using DlutTimetable.Contracts;
using DlutTimetable.Domain;
using DlutTimetable.Windows.Materials;

namespace DlutTimetable.Windows.IntegrationTests;

public sealed class PowerSavingTests
{
    private static void WithSetting(Guid setting,int length,int value,Action<nint> action)
    {
        var data=Marshal.AllocHGlobal(24);
        try
        {
            Marshal.StructureToPtr(setting,data,false);
            Marshal.WriteInt32(data,16,length);Marshal.WriteInt32(data,20,value);
            action(data);
        }
        finally{Marshal.FreeHGlobal(data);}
    }

    [Fact]
    public void SnapshotAndResumePreserveKnownStateWhenReadingFails()
    {
        bool? snapshot=true;
        using var saving=new NativePowerSaving(()=>snapshot);
        Assert.True(saving.Enabled);
        snapshot=null;Assert.False(saving.Observe(0x218,0xA,0));Assert.True(saving.Enabled);
        snapshot=false;Assert.True(saving.Observe(0x218,0x12,0));Assert.False(saving.Enabled);
        Assert.False(saving.Observe(0x218,0x12,0));
        saving.Dispose();snapshot=true;
        Assert.False(saving.Observe(0x218,7,0));Assert.False(saving.Enabled);
    }

    [Theory]
    [InlineData(4,0,false)]
    [InlineData(4,1,true)]
    [InlineData(4,2,null)]
    [InlineData(0,1,null)]
    [InlineData(8,1,null)]
    public void SettingPayloadRequiresTheExpectedLengthAndValue(int length,int value,bool? expected)
        =>WithSetting(NativePowerSaving.Setting,length,value,data=>Assert.Equal(expected,NativePowerSaving.ParseSetting(data)));

    [Fact]
    public void UnrelatedAndRepeatedNotificationsDoNotChangeMaterialState()
    {
        using var saving=new NativePowerSaving(()=>false);
        Assert.Null(NativePowerSaving.ParseSetting(0));
        WithSetting(Guid.Empty,4,1,data=>Assert.False(saving.Observe(0x218,0x8013,data)));
        WithSetting(NativePowerSaving.Setting,4,1,data=>
        {
            Assert.False(saving.Observe(0x1A,0x8013,data));
            Assert.True(saving.Observe(0x218,0x8013,data));
            Assert.False(saving.Observe(0x218,0x8013,data));
        });
        WithSetting(NativePowerSaving.Setting,4,255,data=>Assert.False(saving.Observe(0x218,0x8013,data)));
        Assert.True(saving.Enabled);
    }

    [Fact]
    public void ModernEnergySaverRemainsActiveWhenLegacyBatterySaverIsOff()
    {
        using var saving=new NativePowerSaving(()=>false);
        void Send(int value,bool changed)
            =>WithSetting(NativePowerSaving.EnergySaverSetting,4,value,
                data=>Assert.Equal(changed,saving.Observe(0x218,0x8013,data)));

        Send(2,true);
        WithSetting(NativePowerSaving.Setting,4,0,data=>Assert.False(saving.Observe(0x218,0x8013,data)));
        Assert.False(saving.Observe(0x218,0x12,0));
        Assert.True(saving.Enabled);
        Send(1,false);
        Send(0,true);
        Assert.False(saving.Enabled);
    }

    [Fact]
    public void OwnedPowerMessagesReleaseAndRestoreGlassWithoutChangingSceneOrRunningCommands()=>Sta(()=>
    {
        var display=DisplayLayout.Select(null);
        var initial=new SceneSnapshot(TimetableState.Locked,EdgePhase.Expanded,
            new TimetableGeometry(new(display.WorkArea.X+50,display.WorkArea.Y+50),0.8),new(80,80),EdgeDirection.Right,0.5,WindowLevel.Desktop);
        using var scene=new WindowStateController(initial,TimeProvider.System,a=>a());
        var commands=0;using var host=new NativeHostGroup(scene,_=>commands++,display.Id);
        var failures=new List<Exception>();host.Failed+=failures.Add;
        Assert.True(host.PowerSavingNotificationsRegistered);
        var preference=new MaterialParameters(MaterialKind.LiquidEdge,Dark:true,ForegroundTransparency:.3);
        var shows=0;var releases=0;
        // The message path uses real owned HWNDs; the compositor is controlled
        // separately so this test does not depend on capture/GPU availability.
        host.Material.UseLiveBackdrop((_,_)=>shows++,()=>releases++);
        host.Material.Configure(preference);host.Show();
        void Send(int value)
        {
            WithSetting(NativePowerSaving.Setting,4,value,data=>SendMessageW(host.ObserverHandle,0x218,0x8013,data));
            Dispatcher.CurrentDispatcher.Invoke(()=>{},DispatcherPriority.ApplicationIdle);
        }
        Send(0);Assert.True(host.View.HasLiveBackdrop);
        var before=releases;Send(1);
        Assert.False(host.View.HasLiveBackdrop);Assert.False(host.View.HasMaterial);
        Assert.True(releases>before);Assert.Contains("节电",host.Material.Status);
        Assert.Equal(0,host.Material.CacheBytes);Assert.Equal(preference,host.Material.Parameters);

        host.FollowSystemPowerSaving=false;
        host.Show();
        Assert.True(host.View.HasLiveBackdrop);
        var shownWhileIgnoringPower=shows;
        Send(0);Send(1);
        Assert.Equal(shownWhileIgnoringPower,shows);
        Assert.True(host.View.HasLiveBackdrop);
        host.FollowSystemPowerSaving=true;
        host.Show();
        Assert.False(host.View.HasLiveBackdrop);
        Assert.Contains("节电",host.Material.Status);

        var shown=shows;Send(1);Assert.Equal(shown,shows);
        // Power changes must not show a panel the user has hidden.
        scene.Execute(AppCommandKind.DockToEdge);Send(0);Assert.False(host.View.HasLiveBackdrop);Assert.Equal(shown,shows);
        scene.Execute(AppCommandKind.RestoreTimetable);Assert.True(host.View.HasLiveBackdrop);
        Assert.Equal(initial.State,scene.Current.State);Assert.Equal(initial.Expanded,scene.Current.Expanded);
        Assert.Equal(preference,host.Material.Parameters);Assert.Equal(0,commands);Assert.Empty(failures);
        host.Dispose();Assert.False(host.PowerSavingNotificationsRegistered);
    });

    private static void Sta(Action action)
    {
        Exception? error=null;var thread=new Thread(()=>{try{action();}catch(Exception ex){error=ex;}});
        thread.SetApartmentState(ApartmentState.STA);thread.Start();thread.Join();
        if(error is not null)ExceptionDispatchInfo.Capture(error).Throw();
    }

    [DllImport("user32.dll")]
    private static extern nint SendMessageW(nint window,int message,nint code,nint data);
}
