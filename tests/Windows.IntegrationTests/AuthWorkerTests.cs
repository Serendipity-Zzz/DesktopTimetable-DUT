using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using DlutTimetable.Contracts;
using DlutTimetable.Windows;

namespace DlutTimetable.Windows.IntegrationTests;

public sealed class AuthWorkerTests
{
    private static string Root()
    {
        var path=new DirectoryInfo(AppContext.BaseDirectory);
        while(path is not null && !File.Exists(Path.Combine(path.FullName,"DlutTimetable.slnx")))path=path.Parent;
        return path?.FullName??throw new InvalidOperationException("Repository missing");
    }
    private static string Configuration=>typeof(AuthWorkerTests).Assembly.GetCustomAttribute<AssemblyConfigurationAttribute>()!.Configuration;
    private static string NewScope()=>AuthProfileLocation.ScopeForDataDirectory(Path.Combine(Path.GetTempPath(),"DlutWorkerTests",Guid.NewGuid().ToString("N")))!;
    private static string BuildOutput(string project,string framework)
    {
        var output=new DirectoryInfo(AppContext.BaseDirectory);
        if(output.Parent?.Name=="Windows.IntegrationTests")
            return Path.Combine(output.Parent.Parent!.FullName,project,output.Name);
        return Path.Combine(Root(),"src",project,"bin",Configuration,framework);
    }
    private static string Worker()=>Path.Combine(BuildOutput("DlutTimetable.Desktop","net10.0-windows10.0.19041.0"),
        "AuthWorker","DlutTimetable.AuthWorker.exe");
    [Fact]
    public async Task WorkerTraceUsesTypedStagesAndTheParentCorrelationWithoutLoggingTheNonce()
    {
        var id=Guid.NewGuid();var scope=NewScope();await using var supervisor=new AuthWorkerSupervisor(Worker(),()=>new(2),scope);
        var run=await supervisor.RunAsync(WorkerTaskKind.ReadTimetable,new(2),TimeSpan.FromSeconds(10),correlationId:id);
        Assert.Equal(id,run.Response!.RequestId);
        var path=Path.Combine(AuthProfileLocation.ApplicationDirectoryForScope(scope),"logs","auth-worker.log");
        var lines=File.ReadAllLines(path).Where(line=>line.Contains($"pid={run.ProcessId} ",StringComparison.Ordinal)).ToArray();
        Assert.Contains(lines,line=>line.Contains($"request={id:N} Started",StringComparison.Ordinal));
        Assert.Contains(lines,line=>line.Contains($"request={id:N} Connected",StringComparison.Ordinal));
        Assert.Contains(lines,line=>line.Contains($"request={id:N} RequestValidated",StringComparison.Ordinal));
        Assert.DoesNotContain(lines,line=>line.Contains(run.Response.Nonce,StringComparison.Ordinal));
        var assembly=System.Reflection.Assembly.LoadFrom(Path.ChangeExtension(Worker(),".dll"));
        var stage=assembly.GetType("DlutTimetable.AuthWorker.WorkerTrace")!.GetMethod("Stage")!;
        Assert.True(stage.GetParameters()[0].ParameterType.IsEnum);
    }
    [Fact]
    public void TraceBuffersBoundedStagesUntilValidScopeAndRejectsRebinding()
    {
        // The test host has its own static trace state; child workers cannot bind it.
        var assembly=Assembly.LoadFrom(Path.ChangeExtension(Worker(),".dll"));
        var trace=assembly.GetType("DlutTimetable.AuthWorker.WorkerTrace")!;
        var stage=trace.GetMethod("Stage")!;var bind=trace.GetMethod("Bind")!;
        var started=Enum.Parse(stage.GetParameters()[0].ParameterType,"Started");
        var scope=NewScope();var folder=Path.Combine(AuthProfileLocation.ApplicationDirectoryForScope(scope),"logs");
        for(var i=0;i<24;i++)stage.Invoke(null,[started]);
        Assert.False(Directory.Exists(folder));
        Assert.Null(trace.GetField("folder",BindingFlags.NonPublic|BindingFlags.Static)!.GetValue(null));
        Assert.IsType<ArgumentException>(Assert.Throws<TargetInvocationException>(()=>bind.Invoke(null,[Guid.NewGuid(),"../invalid"])).InnerException);
        var id=Guid.NewGuid();bind.Invoke(null,[id,scope]);
        var lines=File.ReadAllLines(Path.Combine(folder,"auth-worker.log"));
        Assert.Equal(16,lines.Length);
        Assert.All(lines,line=>Assert.Contains($"request={id:N} Started",line));
        Assert.IsType<InvalidOperationException>(Assert.Throws<TargetInvocationException>(()=>bind.Invoke(null,[Guid.NewGuid(),NewScope()])).InnerException);
    }
    [Fact]
    public async Task TenNonInteractiveWorkersExitAndKeepTheirTracesInSeparateScopes()
    {
        for(var i=0;i<10;i++)
        {
            var scope=NewScope();
            await using var supervisor=new AuthWorkerSupervisor(Worker(),()=>new(2),scope);
            var run=await supervisor.RunAsync(WorkerTaskKind.ReadTimetable,new(2),TimeSpan.FromSeconds(10));
            Assert.Equal(0,run.ExitCode);Assert.False(run.Forced);Assert.False(supervisor.Busy);
            Assert.Null(supervisor.ActiveProcessId);
            Assert.Equal(WorkerStatus.UnsupportedSchema,run.Response!.Status);
            var lines=File.ReadAllLines(Path.Combine(AuthProfileLocation.ApplicationDirectoryForScope(scope),"logs","auth-worker.log"));
            Assert.All(lines,line=>Assert.Contains($"request={run.Response.RequestId:N} ",line));
            Assert.Contains(lines,line=>line.EndsWith(" Exit",StringComparison.Ordinal));
            Assert.False(Directory.Exists(AuthProfileLocation.ProfileDirectoryForScope(scope)));
        }
    }
    [Fact]
    public async Task WorkerRejectsDirectLaunchWithoutRestrictedPipe()
    {
        var start=new ProcessStartInfo(Worker()){UseShellExecute=false,CreateNoWindow=true};
        var runtimeRoot=new DirectoryInfo(RuntimeEnvironment.GetRuntimeDirectory()).Parent!.Parent!.Parent!.FullName;
        start.Environment["DOTNET_ROOT"]=runtimeRoot;
        start.Environment["DOTNET_ROOT_"+RuntimeInformation.ProcessArchitecture.ToString().ToUpperInvariant()]=runtimeRoot;
        start.Environment["DOTNET_DISABLE_GUI_ERRORS"]="1";
        using var process=Process.Start(start)!;
        using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(5));await process.WaitForExitAsync(deadline.Token);
        Assert.Equal(78,process.ExitCode);
    }
    [Fact]
    public async Task RestrictedRoundtripReturnsUnsupportedWithoutInventingDatasetOrBrowser()
    {
        await using var supervisor=new AuthWorkerSupervisor(Worker(),()=>new(2),NewScope());
        var run=await supervisor.RunAsync(WorkerTaskKind.ReadTimetable,new(2),TimeSpan.FromSeconds(10));
        Assert.Equal(0,run.ExitCode);Assert.False(run.Forced);Assert.False(run.Cancelled);Assert.False(run.TimedOut);
        Assert.Equal(WorkerStatus.UnsupportedSchema,run.Response!.Status);Assert.Null(run.Response.DatasetJson);Assert.Null(run.Response.Diagnostics);
    }
    [Fact]
    public async Task ChangedGenerationRejectsEvenAnOtherwiseValidWorkerResult()
    {
        await using var supervisor=new AuthWorkerSupervisor(Worker(),()=>new(3),NewScope());
        await Assert.ThrowsAsync<InvalidDataException>(()=>supervisor.RunAsync(WorkerTaskKind.ReadTimetable,new(2),TimeSpan.FromSeconds(10)));
        Assert.False(supervisor.Busy);
    }
    [Fact]
    [Trait("Category","InteractiveBrowser")]
    public async Task RunningBrowserDeadlineCancelsAndTerminatesObservedGroupWithinExitBudget()
    {
        await using var supervisor=new AuthWorkerSupervisor(Worker(),()=>new(2),NewScope());var watch=Stopwatch.StartNew();
        var run=await supervisor.RunAsync(WorkerTaskKind.InteractiveLogin,new(2),TimeSpan.FromSeconds(2));
        Assert.True(run.TimedOut);Assert.False(run.Cancelled);Assert.False(supervisor.Busy);Assert.Null(supervisor.ActiveProcessId);
        Assert.True(watch.Elapsed<TimeSpan.FromSeconds(10));
        foreach(var id in run.Response?.Diagnostics?.ProcessIds??[])
        {Assert.Throws<ArgumentException>(()=>Process.GetProcessById(id));}
    }
    [Fact]
    public async Task PreCancelledBatchDoesNotStartWorker()
    {
        await using var supervisor=new AuthWorkerSupervisor(Worker(),()=>new(2),NewScope());using var cancel=new CancellationTokenSource();cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>supervisor.RunAsync(WorkerTaskKind.InteractiveLogin,new(2),TimeSpan.FromSeconds(10),cancel.Token));
    }
    [Fact]
    public void DesktopHasNoBrowserAssemblyReferenceAndWorkerIsDeployedSeparately()
    {
        var directory=BuildOutput("DlutTimetable.Desktop","net10.0-windows10.0.19041.0");
        Assert.True(File.Exists(Path.Combine(directory,"AuthWorker/DlutTimetable.AuthWorker.exe")));
        Assert.Empty(Directory.GetFiles(directory,"Microsoft.Web.WebView2*.dll",SearchOption.TopDirectoryOnly));
        using var deps=JsonDocument.Parse(File.ReadAllText(Path.Combine(directory,"DlutTimetable.Desktop.deps.json")));
        Assert.DoesNotContain(deps.RootElement.GetProperty("libraries").EnumerateObject(),entry=>entry.Name.StartsWith("Microsoft.Web.WebView2/",StringComparison.Ordinal));
    }
}
