using DlutTimetable.Domain;

namespace DlutTimetable.Tests;

public sealed class ProjectionBoundaryTests
{
    [Fact]
    public void ConflictScanTracksLongSpansAndResetsAtTheNextDay()
    {
        var source=Samples.Dataset;var first=source.Meetings[0];
        var data=ValidatedDataset.Create(source with{Meetings=[
            first with{Id="long",PeriodStart=1,PeriodEnd=6},
            first with{Id="inner-early",PeriodStart=2,PeriodEnd=2},
            first with{Id="inner-late",PeriodStart=5,PeriodEnd=5},
            first with{Id="after",PeriodStart=7,PeriodEnd=7},
            first with{Id="next-day",Weekday=3,PeriodStart=1,PeriodEnd=1}]});
        var rows=TimetableProjector.Week(data,1).Occurrences;
        Assert.Equal(new[]{"long","inner-early","inner-late"},rows.Where(o=>o.HasConflict).Select(o=>o.Meeting.Id));
        Assert.Equal(5,rows.Count);
        Assert.False(rows.Single(o=>o.Meeting.Id=="next-day").HasConflict);
    }

    [Fact]
    public void AdjacentPeriodsSharingAnEndpointAreNotConflicts()
    {
        var source=Samples.Dataset;var first=source.Meetings[0];
        var data=ValidatedDataset.Create(source with{Periods=[new(1,new(8,0),new(9,0)),new(2,new(9,0),new(10,0))],
            Meetings=[first with{PeriodEnd=1},first with{Id="adjacent",PeriodStart=2,PeriodEnd=2}]});
        Assert.All(TimetableProjector.Week(data,1).Occurrences,o=>Assert.False(o.HasConflict));
        var atBoundary=TimetableProjector.Today(data,new(2026,9,1,9,0,0,TimeSpan.FromHours(8)));
        Assert.Equal("adjacent",Assert.Single(atBoundary.Current).Meeting.Id);
    }

    [Fact]
    public void SameStartAndDisconnectedConflictGroupsAreAllMarked()
    {
        var source=Samples.Dataset;var first=source.Meetings[0];
        var data=ValidatedDataset.Create(source with{Meetings=[
            first with{Id="same-a",PeriodEnd=1},first with{Id="same-b",PeriodEnd=3},
            first with{Id="separate-a",PeriodStart=7,PeriodEnd=9},
            first with{Id="separate-b",PeriodStart=8,PeriodEnd=8},
            first with{Id="single",PeriodStart=12,PeriodEnd=12}]});
        var rows=TimetableProjector.Week(data,1).Occurrences;
        Assert.Equal(4,rows.Count(o=>o.HasConflict));Assert.False(rows[^1].HasConflict);
    }

    [Fact]
    public void TodayKeepsConflictsAndNextCourseWithinTheActualDay()
    {
        var source=Samples.Dataset;var first=source.Meetings[0];
        var data=ValidatedDataset.Create(source with{Meetings=[
            first,
            first with{Id="overlap",PeriodStart=2,PeriodEnd=3},
            first with{Id="later",PeriodStart=4,PeriodEnd=4},
            first with{Id="other-day",Weekday=3},
            first with{Id="other-week",Weeks=[2]}]});
        var during=TimetableProjector.Today(data,new(2026,9,1,9,0,0,TimeSpan.FromHours(8)));
        Assert.Equal(TodayScheduleStatus.InProgress,during.Status);
        Assert.Equal(new[]{"m1","overlap"},during.Current.Select(o=>o.Meeting.Id));
        Assert.All(during.Current,o=>Assert.True(o.HasConflict));
        Assert.Equal("later",during.Next!.Meeting.Id);Assert.False(during.Next.HasConflict);
        Assert.Equal(source.Periods[1].End,during.NextChange);
        var finished=TimetableProjector.Today(data,new(2026,9,1,23,0,0,TimeSpan.FromHours(8)));
        Assert.Equal(TodayScheduleStatus.Finished,finished.Status);Assert.Null(finished.NextChange);
        var tomorrow=TimetableProjector.Today(data,new(2026,9,2,8,0,0,TimeSpan.FromHours(8)));
        Assert.Equal("other-day",Assert.Single(tomorrow.Current).Meeting.Id);
        Assert.False(tomorrow.Current[0].HasConflict);
    }

    [Fact]
    public void TodayAllocationsDoNotGrowWithCoursesOnOtherDays()
    {
        var source=Samples.Dataset;var first=source.Meetings[0];
        var small=ValidatedDataset.Create(source);
        var large=ValidatedDataset.Create(source with{Meetings=[first,..Enumerable.Range(0,600)
            .Select(i=>first with{Id="other-"+i,Weekday=3+i%5})]});
        var now=new DateTimeOffset(2026,9,1,8,0,0,TimeSpan.FromHours(8));
        long Measure(ValidatedDataset data)
        {
            for(var i=0;i<10;i++)TimetableProjector.Today(data,now);
            var before=GC.GetAllocatedBytesForCurrentThread();
            for(var i=0;i<20;i++)TimetableProjector.Today(data,now);
            return (GC.GetAllocatedBytesForCurrentThread()-before)/20;
        }
        var baseline=Measure(small);var expanded=Measure(large);
        Assert.True(expanded<=baseline+4096,$"Today allocation grew from {baseline} to {expanded} bytes per refresh.");
        Assert.Equal(Assert.Single(TimetableProjector.Today(small,now).Current),
            Assert.Single(TimetableProjector.Today(large,now).Current));
    }

    [Fact]
    public void TodayKeepsExplicitDatesAfterLocalCalendarChanges()
    {
        var source=Samples.Dataset;
        var data=ValidatedDataset.Create(source with{Coverage=new("DAY",[1],new(2026,9,6)),
            Meetings=[source.Meetings[0] with{Weekday=7,Weeks=[1]}]});
        var adjustment=new CalendarAdjustment(source.AccountId,source.Term.Id,new(2026,8,24),20,source.Periods);
        var onDate=TimetableProjector.Today(data,new(2026,9,6,8,0,0,TimeSpan.FromHours(8)),adjustment);
        Assert.Equal(new DateOnly(2026,9,6),Assert.Single(onDate.Current).Date);
        Assert.Equal(TodayScheduleStatus.NotFetched,
            TimetableProjector.Today(data,new(2026,9,1,8,0,0,TimeSpan.FromHours(8)),adjustment).Status);
    }

    [Theory]
    [InlineData(2026,9,1,7,59,TodayScheduleStatus.Upcoming)]
    [InlineData(2026,9,1,8,0,TodayScheduleStatus.InProgress)]
    [InlineData(2026,9,1,9,45,TodayScheduleStatus.Finished)]
    [InlineData(2026,9,2,8,0,TodayScheduleStatus.NoClasses)]
    [InlineData(2026,8,30,8,0,TodayScheduleStatus.OutsideTerm)]
    public void TodayStatesUseTheActualShanghaiDay(int year,int month,int day,int hour,int minute,TodayScheduleStatus expected)
    {
        var instant=new DateTimeOffset(year,month,day,hour,minute,0,TimeSpan.FromHours(8));
        var view=TimetableProjector.Today(ValidatedDataset.Create(Samples.Dataset),instant);
        Assert.Equal(expected,view.Status);
        Assert.Equal(expected!=TodayScheduleStatus.OutsideTerm,view.IsCovered);
    }
    [Fact]
    public void ConfirmedEmptyWeekIsDifferentFromAnUnfetchedWeek()
    {
        var data=ValidatedDataset.Create(Samples.Dataset with {Coverage=new("WEEK",[2]),Meetings=[],VerifiedEmpty=true});
        var empty=TimetableProjector.Week(data,2);var unknown=TimetableProjector.Week(data,1);
        Assert.Equal(CoverageStatus.Complete,empty.Coverage);Assert.Empty(empty.Occurrences);
        Assert.Equal(CoverageStatus.NotFetched,unknown.Coverage);Assert.Empty(unknown.Occurrences);
        Assert.Equal(TodayScheduleStatus.NotFetched,TimetableProjector.Today(data,new(2026,9,1,8,0,0,TimeSpan.FromHours(8))).Status);
        Assert.Equal(TodayScheduleStatus.NoClasses,TimetableProjector.Today(data,new(2026,9,8,8,0,0,TimeSpan.FromHours(8))).Status);
    }
    [Fact]
    public void ExplicitSundaySourceDateIsNotReplacedByWeekdayOrHolidayGuessing()
    {
        var day=new DateOnly(2026,9,6);
        var data=ValidatedDataset.Create(Samples.Dataset with
        {
            Coverage=new("DAY",[1],day),
            Meetings=[Samples.Dataset.Meetings[0] with{Id="official-dated-sunday",Weekday=7,Weeks=[1]}]
        });
        var row=Assert.Single(TimetableProjector.Week(data,1).Occurrences);
        Assert.Equal(day,row.Date);Assert.Equal(7,SchoolCalendar.Weekday(row.Date));
        Assert.Equal(TodayScheduleStatus.NotFetched,TimetableProjector.Today(data,new(2026,9,1,8,0,0,TimeSpan.FromHours(8))).Status);
        Assert.Equal(TodayScheduleStatus.InProgress,TimetableProjector.Today(data,new(2026,9,6,8,0,0,TimeSpan.FromHours(8))).Status);
    }
    [Fact]
    public void LongNamesArePreservedForDetailsAndInvalidRequiredTextIsRejected()
    {
        var name="唯一识别标记"+new string('长',506);
        var source=Samples.Dataset;var meeting=source.Meetings[0] with{Name=name};
        Assert.Equal(512,name.Length);
        var result=TimetableProjector.Week(ValidatedDataset.Create(source with{Meetings=[meeting]}),1);
        Assert.Equal(name,Assert.Single(result.Occurrences).Meeting.Name);
        Assert.Throws<DatasetValidationException>(()=>ValidatedDataset.Create(source with{Meetings=[meeting with{Name=name+"长"}]}));
        Assert.Throws<DatasetValidationException>(()=>ValidatedDataset.Create(source with{Meetings=[meeting with{Name=null!}]}));
        Assert.Throws<DatasetValidationException>(()=>ValidatedDataset.Create(source with{Meetings=[meeting with{TeacherNames=default}]}));
    }
}
