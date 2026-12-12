using SnappyCalls.Core;
using SnappyCalls.Core.Presets;
using SnappyCalls.Core.Timeline;

internal static class TimelineTests
{
    internal static void Run(Action<string, Action> test)
    {
        test("Timeline: idle-to-combat establishes pull-relative times and action names", () =>
        {
            var collector = new TimelineCollector(); collector.Observe(Frame(10, false));
            var events = collector.Observe(Frame(20, true, Actor(1, 100, 50)), (kind, id) => "Mechanic " + id);
            Check(collector.Active && collector.PullClockKnown && collector.OriginSeconds == 20);
            Check(events.Single().TimeSincePull == 0 && events.Single().Name == "Mechanic 50");
            Check(events.Single().Kind == TimelineEventKind.CastStart && events.Single().SourceBaseId == 100);
        });
        test("Timeline: stable casts are deduplicated and legitimate repeated starts increment occurrence", () =>
        {
            var collector = new TimelineCollector(); collector.Observe(Frame(0, false));
            var first = collector.Observe(Frame(1, true, Actor(1, 100, 50)));
            Check(collector.Observe(Frame(1.05, true, Actor(1, 100, 50, .05f))).Count == 0);
            collector.Observe(Frame(6, true, Actor(1, 100, 0)));
            var second = collector.Observe(Frame(7, true, Actor(1, 100, 50)));
            Check(first.Single().Occurrence == 1 && second.Single().Occurrence == 2);
        });
        test("Timeline: status gain, refresh and parameter transitions remain separate from cast IDs", () =>
        {
            var collector = new TimelineCollector(); collector.Observe(Frame(0, false));
            var initial = collector.Observe(Frame(1, true, Actor(1, 100, 50, statuses: [new(50, 20, 2, 1)])));
            Check(initial.Count == 2 && initial.Single(e => e.Kind == TimelineEventKind.StatusGain).ObservedLate);
            Check(collector.Observe(Frame(1.1, true, Actor(1, 100, 50, .1f, [new(50, 19.9f, 2, 1)]))).Count == 0);
            var changed = collector.Observe(Frame(1.2, true, Actor(1, 100, 50, .2f, [new(50, 19.8f, 2, 2)])));
            Check(changed.Single().Param == 2 && !changed.Single().ObservedLate);
            var refreshed = collector.Observe(Frame(1.3, true, Actor(1, 100, 50, .3f, [new(50, 40, 2, 2)])));
            Check(refreshed.Single().Kind == TimelineEventKind.StatusGain);
        });
        test("Timeline: normalized markers retain raw IDs and duplicate frame events do not repeat", () =>
        {
            var collector = new TimelineCollector(); collector.Observe(Frame(0, false)); collector.Observe(Frame(1, true, Actor(1,100,0)));
            var frame = Frame(2, true, Actor(1,100,0)) with { Lockons = [new(1.99,1,675)], RawLockons = [new(1.99,1,775)] };
            var first = collector.Observe(frame); Check(first.Single().Id == 675 && first.Single().RawId == 775);
            Check(collector.Observe(frame).Count == 0);
            Check(collector.Observe(frame with { TimeSeconds = 3, Lockons = [new(2.99,1,675)], RawLockons = [] }).Single().Occurrence == 2);
        });
        test("Timeline: late casts remain inspectable but cannot be mistaken for fresh trigger starts", () =>
        {
            var collector = new TimelineCollector(); var row = collector.Observe(Frame(20, true, Actor(1,100,50,2))).Single();
            Check(!collector.PullClockKnown && row.ObservedLate && collector.Issue != null);
        });
        test("Timeline: uncalibrated raw markers remain visible but cannot trigger a custom marker call", () =>
        {
            var collector = new TimelineCollector(); collector.Observe(Frame(0,false)); collector.Observe(Frame(1,true,Actor(1,100,0)));
            var rows = collector.Observe(Frame(2,true,Actor(1,100,0)) with { RawLockons = [new(1.99,1,999)] });
            Check(rows.Single().RawOnly && rows.Single().RawId == 999 && rows.Single().Name.Contains("Raw marker"));
            var preset=Preset();preset.Rules.Add(new(){Id="marker",PhaseId="p1",Trigger=PresetTriggerKind.Marker,MarkerId=999,Text="Marker"});
            var engine=new CustomTimelineEngine();Check(engine.Observe(preset,rows,rows.Single().TimeSincePull).Count==0);
        });
        test("Timeline: history is bounded and a new pull resets IDs, time origin and occurrences", () =>
        {
            var collector = new TimelineCollector(); collector.Observe(Frame(0, false)); collector.Observe(Frame(1, true));
            for(int i=1;i<=1100;i++) collector.RecordResolved("repeat", "Call", i);
            Check(collector.History.Count == 1000 && collector.History[0].Occurrence == 101);
            collector.Observe(Frame(1200,false)); Check(collector.History.Count == 1000);
            var next = collector.Observe(Frame(1300,true,Actor(1,100,50))).Single();
            Check(next.Sequence == 1 && next.TimeSincePull == 0 && next.Occurrence == 1 && collector.History.Count == 1);
        });
        test("Timeline: territory changes clear history and phase annotation uses actual anchor time", () =>
        {
            var collector = new TimelineCollector(); collector.Observe(Frame(0,false)); collector.Observe(Frame(1,true));
            collector.RecordResolved("one", "One", 2); collector.RecordResolved("two", "Two", 5);
            collector.SetPhase("p2", 4);
            Check(collector.History[0].PhaseId == "" && collector.History[1].PhaseId == "p2" && collector.History[1].TimeSincePhase == 1);
            collector.Observe(Frame(10,false) with { Territory = 2 }); Check(collector.History.Count == 0);
        });
        test("Custom timeline: event rules honor type, actor and status parameter without helper duplicates", () =>
        {
            var preset=Preset(); preset.Rules.Add(Rule("cast",PresetTriggerKind.CastStart,action:50));
            preset.Rules.Add(new() { Id="status",PhaseId="p1",Trigger=PresetTriggerKind.StatusGain,StatusId=50,StatusParam=2,Text="Status",SourceBaseId=100 });
            var engine=new CustomTimelineEngine();
            var calls=engine.Observe(preset,[Event(1,0,TimelineEventKind.CastStart,50),Event(2,0,TimelineEventKind.CastStart,50,entity:2),Event(3,0,TimelineEventKind.StatusGain,50,param:1)],0);
            Check(calls.Count == 1 && calls[0].RuleId == "cast");
            var status=engine.Observe(preset,[Event(4,.1,TimelineEventKind.StatusGain,50,param:2)],.1);
            Check(status.Single().Text == "Status");
            Check(engine.Observe(preset,[Event(4,.1,TimelineEventKind.StatusGain,50,param:2)],.1).Count == 0);
            Check(engine.Observe(preset,[Event(5,2,TimelineEventKind.CastStart,50)],2).Single().RuleId == "cast");
        });
        test("Custom timeline: delayed event rules retain original cue time and cancel at phase change", () =>
        {
            var preset=Preset(); var rule=Rule("delay",PresetTriggerKind.CastStart,action:50);rule.OffsetSeconds=2;preset.Rules.Add(rule);
            preset.Phases.Add(new() { Id="p2",Name="Second",StartActionId=99,SourceBaseId=100 });
            var engine=new CustomTimelineEngine(); Check(engine.Observe(preset,[Event(1,0,TimelineEventKind.CastStart,50)],0).Count==0);
            var due=engine.Observe(preset,[],2);Check(due.Single().ObservedAtSeconds==0 && due.Single().DueAtSeconds==2);
            engine.Observe(preset,[Event(2,3,TimelineEventKind.CastStart,50)],3);
            engine.Observe(preset,[Event(3,4,TimelineEventKind.CastStart,99)],4);
            Check(engine.CurrentPhaseId=="p2" && engine.PhaseStartedAt==4 && engine.Observe(preset,[],5).Count==0);
        });
        test("Custom timeline: expected early offset fires once, and unknown future phases are clearly unanchored", () =>
        {
            var preset=Preset();preset.Rules.Add(new(){Id="time",PhaseId="p1",Trigger=PresetTriggerKind.Timeline,AtSeconds=10,OffsetSeconds=-3,Text="Prepare"});
            preset.Phases.Add(new(){Id="p2",Name="Second",StartActionId=99,SourceBaseId=100});
            preset.Rules.Add(new(){Id="later",PhaseId="p2",Trigger=PresetTriggerKind.Timeline,AtSeconds=5,Text="Later"});
            var engine=new CustomTimelineEngine();engine.Observe(preset,[],0);
            var upcoming=engine.Upcoming(preset,0);Check(upcoming.Single(e=>e.RuleId=="time").DueAtPullSeconds==7);
            Check(double.IsNaN(upcoming.Single(e=>e.RuleId=="later").DueAtPullSeconds));
            Check(engine.Observe(preset,[],6.9).Count==0);var call=engine.Observe(preset,[],7).Single();Check(call.Expected&&call.Text=="Prepare");
            Check(engine.Observe(preset,[],7).Count==0);
        });
        test("Custom timeline: loading late, clock gaps and an unreliable pull clock never catch up stale timers", () =>
        {
            var preset=Preset();preset.Rules.Add(new(){Id="past",PhaseId="p1",Trigger=PresetTriggerKind.Timeline,AtSeconds=5,Text="Past"});
            var engine=new CustomTimelineEngine();Check(engine.Observe(preset,[],20).Count==0);
            engine.Reset();engine.Observe(preset,[],0);Check(engine.Observe(preset,[],20).Count==0);
            engine.Reset();engine.Observe(preset,[],0,false);Check(engine.Observe(preset,[],5,false).Count==0);
        });
        test("Custom timeline: muted phase anchors still advance, and resolved rules never create a second UMAD call", () =>
        {
            var preset=Preset();preset.Phases[0].Enabled=false;
            preset.Phases.Add(new(){Id="p2",Name="Second",StartActionId=99,SourceBaseId=100});
            preset.Rules.Add(Rule("muted",PresetTriggerKind.CastStart,action:50));
            preset.Rules.Add(new(){Id="resolved",PhaseId="p2",Trigger=PresetTriggerKind.ResolvedCall,ResolvedCallId="ice",Text="ICE"});
            var later=Rule("later",PresetTriggerKind.CastStart,action:51);later.PhaseId="p2";preset.Rules.Add(later);
            var engine=new CustomTimelineEngine();Check(engine.Observe(preset,[Event(1,0,TimelineEventKind.CastStart,50)],0).Count==0);
            engine.Observe(preset,[Event(2,1,TimelineEventKind.CastStart,99)],1);
            Check(engine.Observe(preset,[Event(3,2,TimelineEventKind.CastStart,51)],2).Single().RuleId=="later");
            Check(engine.Observe(preset,[Event(4,3,TimelineEventKind.ResolvedCall,0) with {CallId="ice"}],3).Count==0);
        });
        test("Timeline: oversized or ambiguous actors are rejected and a high-volume event batch is bounded", () =>
        {
            var collector=new TimelineCollector();collector.Observe(Frame(0,false));
            Check(collector.Observe(Frame(1,true,Actor(1,100,50),Actor(1,100,50))).Count==0);
            collector.Reset();collector.Observe(Frame(0,false));
            var actors=Enumerable.Range(1,256).Select(i=>Actor((uint)i,100,50,statuses:Enumerable.Range(1,60).Select(s=>new StatusObservation((uint)s,10,1)).ToArray())).ToArray();
            var rows=collector.Observe(Frame(1,true,actors));Check(rows.Count==512&&collector.History.Count==512&&collector.Issue!=null);
            collector.Reset();collector.Observe(Frame(0,false));
            Check(collector.Observe(Frame(1,true,Enumerable.Range(1,257).Select(i=>Actor((uint)i,100,50)).ToArray())).Count==0);
        });
        test("Custom timeline: changing a profile cancels delays and disabling a scheduled rule prevents output", () =>
        {
            var preset=Preset();var rule=Rule("delay",PresetTriggerKind.CastStart,action:50);rule.OffsetSeconds=2;preset.Rules.Add(rule);
            var engine=new CustomTimelineEngine();engine.Observe(preset,[Event(1,0,TimelineEventKind.CastStart,50)],0);
            rule.Enabled=false;Check(engine.Observe(preset,[],2).Count==0);
            rule.Enabled=true;engine.Observe(preset,[Event(2,3,TimelineEventKind.CastStart,50)],3);
            var other=Preset();other.Id="user-other";Check(engine.Observe(other,[],4).Count==0&&engine.Observe(other,[],5).Count==0);
        });
    }

    private static EncounterPreset Preset()=>new(){Id="user-test",TerritoryId=1,Phases=[new(){Id="p1",Name="First"}],Rules=[]};
    private static PresetRule Rule(string id,PresetTriggerKind kind,uint action)=>new(){Id=id,PhaseId="p1",Trigger=kind,ActionId=action,SourceBaseId=100,Text="{default}"};
    private static TimelineEvent Event(long sequence,double at,TimelineEventKind kind,uint id,uint entity=1,ushort? param=null)
        =>new(sequence,at,at,"p1",kind,id,"Mechanic",100,entity,param,5,1);
    private static ActorSnapshot Actor(uint id,uint actorBase,uint action,float elapsed=0,StatusObservation[]? statuses=null)=>new(id,actorBase,action,elapsed,action==0?0:5,statuses??[]);
    private static CombatSnapshot Frame(double at,bool combat,params ActorSnapshot[] actors)=>new(at,1,combat,0,actors,[],[]);
    private static void Check(bool value){if(!value)throw new InvalidOperationException("Timeline assertion failed.");}
}
