using System.IO;
using System.Text;
using DlutTimetable.Contracts;

namespace DlutTimetable.AuthWorker;

internal enum WorkerTraceStage { Started, Failed, Exit, Connected, RequestValidated, ResponseSent, ImportRejected, WindowShown, ClosingBrowser, EnvironmentCreated, ControllerCreated, ImportResponseRejected, AcademicCasRedirect, NavigationBlocked, BrowserFailed, BrowserExitEvent, Unhandled }

internal static class WorkerTrace
{
    private static Guid correlation;
    private static readonly object gate=new();
    private static readonly Queue<(DateTimeOffset Time,WorkerTraceStage Stage)> pending=new();
    private static string? folder;
    public static void Bind(Guid requestId,string? profileScopeId)
    {
        lock(gate)
        {
            if(requestId==Guid.Empty || correlation!=Guid.Empty)throw new InvalidOperationException("Invalid diagnostic binding.");
            var applicationDirectory=AuthProfileLocation.ApplicationDirectoryForScope(profileScopeId);
            correlation=requestId;
            folder=Path.Combine(applicationDirectory,"logs");
            while(pending.TryDequeue(out var entry))Write(entry.Time,entry.Stage);
        }
    }
    public static void Stage(WorkerTraceStage stage)
    {
        if(!Enum.IsDefined(stage))throw new ArgumentOutOfRangeException(nameof(stage));
        lock(gate)
        {
            var now=DateTimeOffset.UtcNow;
            // No disk writes until a validated request supplies the profile scope.
            if(folder is null)
            {
                if(pending.Count==16)pending.Dequeue();
                pending.Enqueue((now,stage));
                return;
            }
            Write(now,stage);
        }
    }
    private static void Write(DateTimeOffset time,WorkerTraceStage stage)
    {
        try
        {
            Directory.CreateDirectory(folder!);var file=Path.Combine(folder!,"auth-worker.log");
            var line=$"{time:O} pid={Environment.ProcessId} request={correlation:N} {stage}\n";
            if(File.Exists(file) && new FileInfo(file).Length+Encoding.UTF8.GetByteCount(line)>65536)
            {if(File.Exists(file+".1"))File.Move(file+".1",file+".2",true);File.Move(file,file+".1",true);}
            // Fixed internal stage names only. Never include exception text, URLs, nonce, headers or response bodies.
            File.AppendAllText(file,line);
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){}
    }
}
