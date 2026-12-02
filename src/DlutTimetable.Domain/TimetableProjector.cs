namespace DlutTimetable.Domain;

public sealed record Occurrence(Meeting Meeting, DateOnly Date, TimeOnly Start, TimeOnly End, bool HasConflict);
public enum CoverageStatus { Complete, PartialDay, NotFetched, OutsideTerm }
public sealed record WeekProjection(int Week, CoverageStatus Coverage, IReadOnlyList<Occurrence> Occurrences);
public enum TodayScheduleStatus { NotFetched, OutsideTerm, NoClasses, Upcoming, InProgress, Finished }
public sealed record TodayProjection(TodayScheduleStatus Status, IReadOnlyList<Occurrence> Current, Occurrence? Next)
{
    public bool IsCovered=>Status is not (TodayScheduleStatus.NotFetched or TodayScheduleStatus.OutsideTerm);
    // Shanghai local time. Null means the projection is stable through the rest of this date.
    public TimeOnly? NextChange { get; init; }
}

public static class TimetableProjector
{
    public static WeekProjection Week(ValidatedDataset validated, int week,CalendarAdjustment? calendar=null)
        => Project(validated,week,calendar,null);

    private static WeekProjection Project(ValidatedDataset validated,int week,CalendarAdjustment? calendar,DateOnly? onDate)
    {
        var data = validated.Value;
        calendar?.ValidateFor(validated);
        var term=calendar?.Term(data.Term)??data.Term;var periods=calendar?.Periods??data.Periods;
        if (week < 1 || week > term.WeekCount) return new(week, CoverageStatus.OutsideTerm, []);
        var day=data.Coverage.Kind=="DAY";
        var covered=day?SchoolCalendar.TeachingWeek(term,data.Coverage.Date!.Value)==week:data.Coverage.Weeks.Contains(week);
        if (!covered) return new(week, CoverageStatus.NotFetched, []);
        // Today needs only one day's rows. Filter before allocating occurrences
        // and checking conflicts, so minute updates do not rebuild the full week.
        var weekday=onDate is {} date?SchoolCalendar.Weekday(date):0;
        var rows = data.Meetings.Where(m => (onDate is null || (day?data.Coverage.Date==onDate:m.Weekday==weekday))
            && (day || m.Weeks.Contains(week))).Select(m => new Occurrence(m,
            day?data.Coverage.Date!.Value:SchoolCalendar.DateOf(term, week, m.Weekday),
            periods.Single(p => p.Index == m.PeriodStart).Start,
            periods.Single(p => p.Index == m.PeriodEnd).End, false)).OrderBy(o => o.Date).ThenBy(o => o.Start).ToArray();
        // Rows are ordered by date/start. An overlap can only come from an
        // earlier row's furthest end or the immediately following start.
        // Scan once instead of comparing every course with the whole week.
        var latestEnd=TimeOnly.MinValue;
        for(var i=0;i<rows.Length;i++)
        {
            var row=rows[i];
            if(i==0 || rows[i-1].Date!=row.Date)latestEnd=TimeOnly.MinValue;
            var overlapsEarlier=latestEnd>row.Start;
            var overlapsLater=i+1<rows.Length && rows[i+1].Date==row.Date && rows[i+1].Start<row.End;
            if(overlapsEarlier || overlapsLater)rows[i]=row with{HasConflict=true};
            if(row.End>latestEnd)latestEnd=row.End;
        }
        return new(week, data.Coverage.Kind == "DAY" ? CoverageStatus.PartialDay : CoverageStatus.Complete, rows);
    }
    public static TodayProjection Today(ValidatedDataset validated, DateTimeOffset instant,CalendarAdjustment? calendar=null)
    {
        var data = validated.Value;
        var local = SchoolCalendar.ShanghaiTime(instant);
        var date = DateOnly.FromDateTime(local);
        var time = TimeOnly.FromDateTime(local);
        var term=calendar?.Term(data.Term)??data.Term;
        var projection = Project(validated, SchoolCalendar.TeachingWeek(term, date),calendar,date);
        if(projection.Coverage==CoverageStatus.OutsideTerm)return new(TodayScheduleStatus.OutsideTerm,[],null);
        var covered = projection.Coverage == CoverageStatus.Complete ||
            (projection.Coverage == CoverageStatus.PartialDay && data.Coverage.Date == date);
        if(!covered)return new(TodayScheduleStatus.NotFetched,[],null);
        var today = projection.Occurrences;
        var current=today.Where(o=>o.Start<=time && time<o.End).ToArray();
        var next=today.FirstOrDefault(o=>o.Start>time);
        var status=current.Length>0?TodayScheduleStatus.InProgress:next is not null?TodayScheduleStatus.Upcoming:
            today.Count>0?TodayScheduleStatus.Finished:TodayScheduleStatus.NoClasses;
        TimeOnly? nextChange=next?.Start;
        foreach(var occurrence in current)
            if(nextChange is null || occurrence.End<nextChange)nextChange=occurrence.End;
        return new(status,current,next){NextChange=nextChange};
    }
}
