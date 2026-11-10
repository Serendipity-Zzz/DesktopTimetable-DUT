using System.Collections.Immutable;
using System.Text.Json;
using DlutTimetable.Domain;
using DlutTimetable.Infrastructure;

if(args.Length!=3 || args[2] is not ("ClearFrosted" or "LiquidEdge" or "Solid"))
    throw new ArgumentException("Usage: ResourceFixture <new-data-directory> <synthetic-fixture.json> <material>");
var directory=Path.GetFullPath(args[0]);
if(Path.Exists(directory))throw new IOException("Fixture output must be a new directory.");
for(var parent=Directory.GetParent(directory);parent is not null;parent=parent.Parent)
    if(parent.Exists && (parent.Attributes&FileAttributes.ReparsePoint)!=0)
        throw new IOException("Fixture output must not pass through a directory link.");
var source=(await DatasetJson.ReadFileAsync(args[1])).Value;
if(!source.Synthetic)throw new InvalidDataException("Only a synthetic fixture may seed a resource observation.");
var weeks=Enumerable.Range(1,source.Term.WeekCount).ToImmutableArray();
var meetings=Enumerable.Range(0,40).Select(i=>source.Meetings[0] with
{
    Id=$"resource-meeting-{i}",CourseId=$"resource-course-{i}",Name=$"虚构课程 {i+1:D2}",
    TeacherNames=["虚构教师"],Location=$"虚构教室 {i+1:D2}",
    Weekday=i/6+1,PeriodStart=i%6*2+1,PeriodEnd=i%6*2+2,Weeks=weeks
}).ToImmutableArray();
var dataset=ValidatedDataset.Create(source with{Coverage=new("TERM",weeks),Meetings=meetings});
if(TimetableProjector.Week(dataset,1).Occurrences.Count!=40)
    throw new InvalidDataException("Expected 40 weekly occurrences.");
Directory.CreateDirectory(directory);
using(var store=new SqliteStore(Path.Combine(directory,"timetable.db")))await store.ReplaceAsync(dataset);
using(var settings=new SettingsStore(Path.Combine(directory,"settings.json")))
    await settings.SaveAsync(new AppSettings
    {
        StartupInitialized=true,StartupDesired=false,Material=args[2],LastSelectedWeek=1,
        X=60,Y=60,Scale=1,State=TimetableState.Locked
    });
await File.WriteAllBytesAsync(Path.Combine(directory,"fixture-metadata.json"),JsonSerializer.SerializeToUtf8Bytes(new
{
    Synthetic=true,WeeklyOccurrences=40,Material=args[2],Scale=1,DemoMode=false,
    CreatedUtc=DateTimeOffset.UtcNow,Account="fictional-local-account"
},new JsonSerializerOptions{WriteIndented=true}));
Console.WriteLine("Created isolated validated 40-course cache: "+directory);
