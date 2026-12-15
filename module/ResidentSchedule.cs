using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using CleverCrow.Fluid.BTs.Trees;
using CleverCrow.Fluid.BTs.Tasks;
using HarmonyLib;
using _Mirthwood.Scripts.Demo.Crafting;
using Lowscope.Saving;
using Lowscope.Saving.Components;
using _Mirthwood.Scripts.Demo.Menus;
using _Mirthwood.Scripts.Demo.Items;
using _Mirthwood.Scripts.Demo.OnlineMultiplayer;
using _Mirthwood.Scripts.Runtime.Demo.Triggers;
using UnityEngine;
using UnityEngine.AI;
using _Mirthwood.Scripts.Demo.Chat;
using _Mirthwood.Scripts.Demo.Combat;
using _Mirthwood.Scripts.Demo.Utils;
using _Mirthwood.Scripts.Demo.Weather;
using Shift = Mirthwood.Echoes.WorkRoster.Shift;

namespace Mirthwood.Echoes
{
    internal static class ResidentSchedule
    {
        static readonly Dictionary<string, Shift[]> Jobs = WorkRoster.Shifts.Where(s => s.HasTarget)
            .GroupBy(s => s.ResidentId).ToDictionary(g => g.Key, g => g.ToArray());
        static readonly Dictionary<string, Shift[]> Shops = WorkRoster.Shifts.Where(s => s.Serves && s.RegisterId.Length != 0)
            .GroupBy(s => s.RegisterId).ToDictionary(g => g.Key, g => g.OrderBy(s => s.Start).ToArray());
        static readonly ConditionalWeakTable<NPCController, Duty> Duties = new ConditionalWeakTable<NPCController, Duty>();
        static readonly HashSet<Duty> CleaningDuties = new HashSet<Duty>();
        static readonly Type Npc = typeof(NPCController);
        static readonly System.Reflection.FieldInfo ActiveTree = AccessTools.Field(Npc, "_activeTreeRef");
        static readonly System.Reflection.FieldInfo Quest = AccessTools.Field(Npc, "questLocation");
        static readonly System.Reflection.FieldInfo Leader = AccessTools.Field(Npc, "_companionLeader");
        static readonly System.Reflection.FieldInfo Combat = AccessTools.Field(Npc, "inCombatMode");
        static readonly System.Reflection.FieldInfo Locked = AccessTools.Field(Npc, "_eventLockActive");
        static readonly System.Reflection.FieldInfo Fleeing = AccessTools.Field(Npc, "_isFleeingFromThreat");
        static bool installed;

        internal static void Install(Harmony hooks)
        {
            var build = Npc.Assembly.ManifestModule.ModuleVersionId;
            if (build != new Guid("aa3dd028-9e0e-4e48-bb04-aae42a4099c4") &&
                build != new Guid("f92e337a-63f8-46f5-a77a-758899745270")) return;
            hooks.CreateClassProcessor(typeof(Routine)).Patch();
            hooks.CreateClassProcessor(typeof(RouteOwner)).Patch();
            hooks.CreateClassProcessor(typeof(Loading)).Patch();
            hooks.CreateClassProcessor(typeof(Meal)).Patch();
            hooks.CreateClassProcessor(typeof(Admission)).Patch();
            hooks.CreateClassProcessor(typeof(Arrival)).Patch();
            hooks.CreateClassProcessor(typeof(LeisureWalk)).Patch();
            SeedCommute.Install(hooks);
            ShopRegister.Install(hooks);
            installed = true;
        }

        static int Today => Mathf.FloorToInt(DayNightCycle.Instance.Now);
        static int Minute => Mathf.Clamp(Mathf.FloorToInt(DayNightCycle.Instance.timeOfDay * 1440f + .0001f), 0, 1439);
        const string BrightoakGeneral = "Brightoak-Storefront General Variant-be514";

        static Vector3 Point(Shift s) => new Vector3(s.X, s.Y, s.Z);

        static bool Safe(NPCController npc) => npc && npc.gameObject.activeInHierarchy && !npc.IsDead && !npc.IsDying &&
            !npc.DataContainer.data.InCombat && !(UnityEngine.Object)Quest.GetValue(npc) && !(UnityEngine.Object)Leader.GetValue(npc) &&
            !(bool)Combat.GetValue(npc) && !(bool)Locked.GetValue(npc) && !(bool)Fleeing.GetValue(npc);

        // Partner selection can run before the first duty tick. Identity of the
        // ordinary tree is required for both parties, enrollment only for the seller.
        internal static bool SafeOrdinary(NPCController npc) => Solo && DayNightCycle.Instance &&
            npc && npc.isActiveAndEnabled && npc.HasAuthority && Safe(npc) &&
            Duties.TryGetValue(npc, out var duty) && duty.Tree != null &&
            ReferenceEquals(duty.Tree, ActiveTree.GetValue(npc));

        static bool SeedWindow(Shift[] jobs) => jobs.Any(s => s.RegisterId == WorkRoster.SeedMarket &&
            WorkRoster.Scheduled(s, Today) && Minute >= s.Start - SeedCommute.LeadMinutes(s) - 60 && Minute < s.End);

        internal static bool SeedPriority(NPCController npc) => SafeOrdinary(npc) &&
            npc.CharacterInfo?.id is string id && Jobs.TryGetValue(id, out var jobs) && SeedWindow(jobs);

        static int LeadMinutes(Shift shift) => shift.RegisterId == WorkRoster.SeedMarket
            ? SeedCommute.LeadMinutes(shift) : WorkRoster.IsTavern(shift) ? 120 : 20;

        static Shift Current(Shift[] jobs, int minute, int day)
        {
            foreach (var s in jobs) if (WorkRoster.Scheduled(s, day) && WorkRoster.Active(s, minute)) return s;
            foreach (var s in jobs) if (WorkRoster.Scheduled(s, day) &&
                (s.Start + 1440 - minute) % 1440 <= LeadMinutes(s)) return s;
            return null;
        }

        // Insert a running child only in the ordinary selector. Fluid finishes an already
        // running meal, rest or conversation before it considers the new child.
        [HarmonyPatch(typeof(NPCController), "ResetDefaultBehaviorTree")]
        static class Routine
        {
            static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                var selector = AccessTools.Method(typeof(BehaviorTreeBuilder), "Selector", new[]{typeof(string)});
                foreach (var code in instructions) {
                    yield return code;
                    if (code.Calls(AccessTools.Method(Npc, "GetWorkTree"))) {
                        yield return new CodeInstruction(OpCodes.Ldarg_0);
                        yield return CodeInstruction.Call(typeof(Routine), nameof(SpareTime));
                    }
                    if (code.Calls(selector)) {
                        yield return new CodeInstruction(OpCodes.Ldarg_0);
                        yield return CodeInstruction.Call(typeof(Routine), nameof(AddDuty));
                    }
                }
            }

            static BehaviorTreeBuilder AddDuty(BehaviorTreeBuilder builder, NPCController npc)
            {
                if (Duties.TryGetValue(npc, out var previous)) {
                    previous.StopCleaning();
                    previous.RestoreDistance();
                }
                Duties.Remove(npc);
                var duty = new Duty(npc);
                Duties.Add(npc, duty);
                return builder.Do("Work shift", duty.Tick);
            }

            static BehaviorTree SpareTime(BehaviorTree stock, NPCController npc)
            {
                if (!Duties.TryGetValue(npc, out var duty)) return stock;
                // Preserve the native branch for a replacement or a switch to co-op.
                return new BehaviorTreeBuilder(npc.gameObject).Sequence("Unscheduled work")
                    .Condition(() => !Solo || !duty.ScheduledToday || duty.NativeWork)
                    .Splice(stock).End().Build();
            }

            static void Postfix(NPCController __instance, BehaviorTree ____behaviorTree)
            {
                if (Duties.TryGetValue(__instance, out var duty)) duty.Tree = ____behaviorTree;
            }
        }

        [HarmonyPatch(typeof(SaveMaster), nameof(SaveMaster.SyncLoad))]
        static class Loading
        {
            static void Prefix()
            {
                foreach (var duty in CleaningDuties.ToArray()) duty.StopCleaning();
            }
        }

        // Quest, household and combat takeovers can suspend the ordinary tree
        // without another Tick. Return the agent setting before native movement.
        [HarmonyPatch]
        static class RouteOwner
        {
            static IEnumerable<System.Reflection.MethodBase> TargetMethods()
            {
                yield return AccessTools.Method(Npc, "Update");
                yield return AccessTools.Method(Npc, "OnDisable");
            }

            static void Prefix(NPCController __instance, System.Reflection.MethodBase __originalMethod)
            {
                if (!Duties.TryGetValue(__instance, out var duty)) return;
                if (duty.Cleaning) {
                    if (__originalMethod.Name == "OnDisable") duty.StopCleaning();
                    else duty.UpdateCleaning();
                }
                if (!duty.PrecisionWalk) return;
                if (__originalMethod.Name == "OnDisable" || !Solo || !Ordinary(__instance, out _) ||
                    !Safe(__instance) || !duty.OwnsPath) duty.RestoreDistance();
            }
        }

        // Fluid resumes the current child even after the shift starts. Only a live
        // relaxation walk owns this reservation. Leave meals and animations alone.
        [HarmonyPatch(typeof(NavigateToBbTarget), "OnUpdate")]
        static class LeisureWalk
        {
            static bool Prefix(string ___VarName, NavMeshAgent ____agent, Transform ____targetTransform, ref TaskStatus __result)
            {
                if (___VarName != "relaxLocation" || !____agent || !____targetTransform || !Solo || !DayNightCycle.Instance)
                    return true;
                var npc = ____agent.GetComponent<NPCController>();
                if (!npc || !Ordinary(npc, out var duty) || !duty.HandOver(____agent, ____targetTransform)) return true;
                __result = TaskStatus.Failure;
                return false;
            }
        }

        static bool ServicePriority(Shift shift) => shift != null && shift.Serves &&
            (shift.RegisterId.Contains("Storefront Inn Variant") ||
             shift.RegisterId == BrightoakGeneral);

        // Only GetRelaxTree builds this node. A successful step runs the native
        // OnExit and Release spot child. Never clear an animation or seat here.
        sealed class RelaxLoop : PerformActionLoop
        {
            internal RelaxLoop() : base(new CleverCrow.Fluid.BTs.Tasks.Actions.TimeMonitor()) { }

            protected override TaskStatus OnUpdate()
            {
                if (AnimationName == "poseRead" && Character is NPCController npc && npc && Solo &&
                    DayNightCycle.Instance && Ordinary(npc, out var duty) && duty.CanFinishReading()) {
                    var body = npc.Visuals?.Data?.SkeletonAnimation;
                    if (body && body.isActiveAndEnabled &&
                        body.AnimationState?.GetCurrent(1)?.Animation?.Name == AnimationName)
                        return TaskStatus.Success;
                }
                return base.OnUpdate();
            }
        }

        // These entrances lead into a single-file strip behind the counter.
        // Briar and Greyshore staff enter from the east, Crossroads staff from the west.
        // Put the keeper deeper inside so the cleaner can leave without
        // pushing the keeper off the register. Only borrow the post geometry.
        static Shift MobileSlot(Shift job)
        {
            const string briar = "Brightoak-Storefront Inn Variant-13639";
            const string crossroads = "Lonely Plains-Storefront Inn Variant (2)-fb9fc";
            const string greyshore = "Stormreach Coast-Storefront Inn Variant (2)-8d055";
            if ((job.RegisterId != briar && job.RegisterId != crossroads && job.RegisterId != greyshore) ||
                !Shops.TryGetValue(job.RegisterId, out var pair) || pair.Length != 2) return job;
            if (pair[0] != job && pair[1] != job) return job;
            var other = pair[0] == job ? pair[1] : pair[0];
            if (WorkRoster.IsCleaner(job) == WorkRoster.IsCleaner(other) ||
                job.Start != other.Start || job.End != other.End) return job;
            if (job.RegisterId == briar && WorkRoster.IsCleaner(job)) {
                // Native stationary Clifford must keep his own east post.
                var keeper = Unique(other, UnityEngine.Object.FindObjectsOfType<NPCController>());
                if (!keeper || !keeper.enabled) return job;
            }
            return other;
        }

        internal static Shift CounterSlot(NPCController worker, Shift shift) =>
            shift.Serves && worker.enabled && Duties.TryGetValue(worker, out var duty) ? duty.SlotFor(shift) : shift;

        sealed class Duty
        {
            readonly NPCController npc;
            readonly Vitals vitals;
            Shift[] shifts;
            internal bool Enrolled => shifts != null && Id == npc.CharacterInfo?.id;
            internal bool ScheduledToday => Enrolled && DayNightCycle.Instance &&
                shifts.Any(s => WorkRoster.Scheduled(s, Today));
            internal bool OnDuty => Current(shifts, Minute, Today) != null;
            internal bool NativeWork => arrived && Post.HasValue && current != null && !current.Serves && WorkRoster.Active(current, Minute) &&
                Productive.Contains(current.Role);
            internal Reservable Seat;
            internal string Inn;
            static readonly HashSet<string> Productive = new HashSet<string> {
                "Miner", "Woodcutter", "Baker", "Herbalist", "Hunter", "Tracker", "Poultry farmer",
                "Farm helper", "Garden helper", "Grower", "Harvest sorter"
            };
            readonly NavMeshAgent agent;
            readonly NPCChatController chat;
            internal string Id;
            internal BehaviorTree Tree;
            Shift current, counterSlot;
            internal Shift SlotFor(Shift job) => current == job && counterSlot != null ? counterSlot : job;
            string session;
            internal Shift Assignment => !Cleaning && arrived && session == NativeCues.Session && agent &&
                day == Today && site && site.isActiveAndEnabled && agent.isActiveAndEnabled &&
                agent.isOnNavMesh && !agent.isOnOffMeshLink && !agent.pathPending && !agent.hasPath ? current : null;
            bool arrived;
            int day;
            System.Random random;
            float next, deadline, nextSiteCheck, waitForSiteUntil;
            TradeContextMenu site;
            int failures;
            Vector3 destination;
            bool walking;
            // One accepted post per shift. Never search for a new one in a trade query.
            internal Vector3? Post { get; private set; }
            internal Vector3 PositionFor(Shift shift) => current == shift && Post.HasValue ? Post.Value : Point(shift);
            int candidateIndex;
            float nextStroll;
            bool blocked;

            internal Duty(NPCController actor)
            {
                npc = actor;
                vitals = npc.GetComponent<Vitals>();
                chat = npc.GetComponent<NPCChatController>();
                agent = npc.GetComponent<NavMeshAgent>();
            }

            float previousDistance;
            internal bool PrecisionWalk { get; private set; }
            internal bool OwnsPath => walking && agent && agent.isActiveAndEnabled && agent.isOnNavMesh &&
                (agent.destination - destination).sqrMagnitude < .04f;

            internal void RestoreDistance()
            {
                if (PrecisionWalk && agent && agent.stoppingDistance == .05f)
                    agent.stoppingDistance = previousDistance;
                PrecisionWalk = false;
            }

            void Release()
            {
                RestoreDistance();
                if (OwnsPath && !agent.isOnOffMeshLink) agent.ResetPath();
                walking = false;
            }

            internal bool ProtectCommute => SeedWindow(shifts) &&
                npc.HasAuthority && Safe(npc) && !(chat && chat.IsChatting);

            bool CanRedirect => npc.isActiveAndEnabled && npc.HasAuthority && Safe(npc) &&
                session == NativeCues.Session && !(chat && (chat.IsChatting || GroupGathering.Holds(chat))) &&
                agent && agent.isActiveAndEnabled && agent.isOnNavMesh && !agent.isOnOffMeshLink;

            internal bool DeferLeisure() => ProtectCommute || CanRedirect && ReadyForService();

            internal bool CanFinishReading() => CanRedirect && !agent.pathPending && !agent.hasPath &&
                npc.Blackboard.Generic.TryGetValue("relaxLocation", out var value) &&
                value is Reservable place && place && ReadyForService();

            bool ReadyForService()
            {
                var job = Current(shifts, Minute, Today);
                return ServicePriority(job) && SiteReady(job);
            }

            bool SiteReady(Shift job)
            {
                if ((!site || ServicePriority(job) && !site.isActiveAndEnabled) && Time.time >= nextSiteCheck) {
                    nextSiteCheck = Time.time + 5;
                    site = Counter(job.RegisterId);
                }
                return site && site.isActiveAndEnabled;
            }

            internal bool HandOver(NavMeshAgent walker, Transform target)
            {
                if (agent != walker || !CanRedirect || agent.pathPending ||
                    (agent.hasPath && (agent.destination - target.position).sqrMagnitude > .25f) ||
                    !npc.Blackboard.Generic.TryGetValue("relaxLocation", out var value) ||
                    !(value is Reservable place) || !place || place.transform != target) return false;
                var job = Current(shifts, Minute, Today);
                if (!(ServicePriority(job) || job?.RegisterId == WorkRoster.SeedMarket) || !SiteReady(job)) return false;

                // Failure skips the native Release spot child. Consume its exact
                // reservation once and start the ordinary route without a selector delay.
                if (agent.hasPath) agent.ResetPath();
                npc.Blackboard.Generic.Remove("relaxLocation");
                Seat = null;
                place.Release();
                Tick();
                return true;
            }

            // The cleaner is still a full counter worker. Only step away after
            // both named workers have actually qualified at this register.
            internal bool Cleaning { get; private set; }
            NPCController keeper;
            bool restOnReturn;
            float nextVisit, nextIdentityCheck;
            Vector3 visitCounter;

            bool NeedsRest()
            {
                var needs = vitals ? vitals.GetCurrentVitals() : null;
                float hour = DayNightCycle.Instance.timeOfDay;
                return needs != null && needs.maxEnergyDrain > 60 && (hour > .75f || hour < .25f);
            }

            bool Covered()
            {
                if (!SafeOrdinary(npc) || !Enrolled || !CanRedirect || day != Today || NeedsRest() ||
                    !SaveMaster.IsSlotLoaded() || TradeMenuController.IsOpen() ||
                    !Post.HasValue || !site || !site.isActiveAndEnabled ||
                    site.GetComponent<Saveable>()?.SaveIdentification != current.RegisterId ||
                    !WorkRoster.Active(current, Minute) || !WorkRoster.Scheduled(current, Today) ||
                    !Shops.TryGetValue(current.RegisterId, out var pair) || pair.Length != 2)
                    return false;

                var server = pair[0] == current ? pair[1] : pair[0];
                var counter = site.transform.position;
                if (server.ResidentId == current.ResidentId || WorkRoster.IsCleaner(server) ||
                    !WorkRoster.Active(server, Minute) || !WorkRoster.Scheduled(server, Today) ||
                    (Cleaning && (counter - visitCounter).sqrMagnitude > .0001f)) return false;

                if (!Cleaning || Time.time >= nextIdentityCheck) {
                    // Pin this particular colleague, not any replacement with a similar name.
                    var residents = UnityEngine.Object.FindObjectsOfType<NPCController>();
                    var partner = Unique(server, residents);
                    if (!partner || (Cleaning && partner != keeper) || Unique(current, residents) != npc)
                        return false;
                    keeper = partner;
                    nextIdentityCheck = Time.time + .5f;
                }
                if (!keeper || keeper.CharacterInfo?.id != server.ResidentId ||
                    keeper.CharacterInfo.name?.Trim() != server.Name || npc.CharacterInfo.name?.Trim() != current.Name ||
                    string.IsNullOrEmpty(Plugin.Owner(npc))) return false;
                var partnerChat = keeper.GetComponent<NPCChatController>();
                return !(partnerChat && (partnerChat.IsChatting || GroupGathering.Holds(partnerChat))) &&
                    Present(server, counter, keeper) && (Cleaning || Present(current, counter, npc));
            }

            void TryCleaning()
            {
                if (!WorkRoster.IsCleaner(current)) return;
                if (restOnReturn) {
                    restOnReturn = false;
                    nextVisit = Time.time + 5;
                }
                if (Time.time < nextVisit || Minute >= current.End - 15) return;
                nextVisit = Time.time + 2;
                if (!Covered()) return;
                visitCounter = site.transform.position;
                if (!TavernCleaning.Tick(npc, current, agent, Post.Value, visitCounter)) return;
                Cleaning = true;
                arrived = false;
                CleaningDuties.Add(this);
            }

            internal void UpdateCleaning()
            {
                if (!Covered()) {
                    StopCleaning();
                    return;
                }
                if (!TavernCleaning.Tick(npc, current, agent, Post.Value, visitCounter))
                    FinishVisit();
            }

            internal void StopCleaning()
            {
                if (!Cleaning) return;
                TavernCleaning.Cancel(npc);
                FinishVisit();
            }

            void FinishVisit()
            {
                CleaningDuties.Remove(this);
                Cleaning = false;
                keeper = null;
                arrived = false;
                restOnReturn = true;
                next = 0; // The ordinary duty owns the return trip and must confirm arrival again.
            }

            internal TaskStatus Tick()
            {
                if (Cleaning) {
                    if (Covered()) return TaskStatus.Continue;
                    StopCleaning();
                }
                var id = npc.CharacterInfo?.id;
                bool eligible = Solo && DayNightCycle.Instance && npc.HasAuthority;
                if (Id != id || !eligible) {
                    if (npc.HasAuthority && session == NativeCues.Session) Release();
                    ForgetPost();
                    walking = false;
                    current = null;
                    shifts = null;
                    Id = null;
                    if (!eligible) return TaskStatus.Failure;
                    Id = id;
                    if (id != null) Jobs.TryGetValue(id, out shifts);
                }
                if (!Enrolled) return TaskStatus.Failure;
                int today = Today;
                var job = Current(shifts, Minute, today);
                if (chat && ScheduledToday && (chat.IsChatting ||
                    job != null && WorkRoster.IsTavern(job) && GroupGathering.Holds(chat))) return TaskStatus.Continue;
                if (session != NativeCues.Session || current != job || day != today) {
                    if (session == NativeCues.Session) Release();
                    else { RestoreDistance(); walking = false; }
                    session = NativeCues.Session;
                    ForgetPost();
                    day = today;
                    random = new System.Random(Id.GetHashCode() ^ day);
                    current = job;
                    counterSlot = null;
                    keeper = null;
                    restOnReturn = false;
                    nextVisit = nextSiteCheck = 0;
                    waitForSiteUntil = ServicePriority(job) ? Time.time + 5 : 0;
                    site = null;
                    failures = 0;
                    next = 0;
                }
                if (job == null) return TaskStatus.Failure;
                // Wait for the actual counter, including its native quest activation.
                if (job.Serves) {
                    if (!SiteReady(job)) {
                        counterSlot = null;
                        Release();
                        ForgetPost();
                        // Allow one lookup retry during scene activation. A genuinely
                        // unavailable counter must still yield to the ordinary selector.
                        if (Time.time < waitForSiteUntil && CanRedirect) return TaskStatus.Continue;
                        return TaskStatus.Failure;
                    }
                    if (counterSlot == null) counterSlot = MobileSlot(job);
                    waitForSiteUntil = 0;
                }
                if (!Safe(npc)) { arrived = false; return TaskStatus.Continue; }
                // Meals are assumed at work. Only the native evening sleep threshold releases duty here.
                if (NeedsRest()) {
                    Release();
                    arrived = false;
                    next = 0;
                    return TaskStatus.Failure;
                }
                // Preserve an ongoing tool stroke without issuing a walk or a turn.
                if (job.Serves && WorkingAtAnvil(npc, job, site.transform.position)) {
                    Release();
                    ForgetPost();
                    arrived = true;
                    failures = 0;
                    next = 0;
                    return TaskStatus.Continue;
                }
                if (failures >= 3) {
                    // A clerk waiting for a route must not begin a native outing.
                    if (Time.time < next) return job.Serves ? TaskStatus.Continue : TaskStatus.Failure;
                    failures = 0;
                }
                if (!agent || !agent.isActiveAndEnabled || !agent.isOnNavMesh) {
                    arrived = false;
                    return TaskStatus.Failure;
                }
                if (agent.isOnOffMeshLink) return TaskStatus.Continue;
                if (Time.time < next) return NativeWork ? TaskStatus.Failure : TaskStatus.Continue;
                var counter = job.Serves ? site.transform.position : default;
                var feet = npc.transform.position;
                if (Post.HasValue && !FestivalPost.Clear(job, npc, Post.Value, counter)) {
                    arrived = false;
                    // A passing actor can block trade immediately without forcing a
                    // change of route. Confirm the obstruction on a later tick.
                    if (!blocked) {
                        blocked = true;
                        next = Time.time + 1;
                        return TaskStatus.Continue;
                    }
                    Release();
                    ForgetPost();
                }
                blocked = false;
                if (walking) {
                    if (Time.time < deadline && (agent.pathPending || agent.hasPath &&
                        agent.pathStatus == NavMeshPathStatus.PathComplete &&
                        agent.remainingDistance > agent.stoppingDistance + .1f)) {
                        next = Time.time + 1;
                        return TaskStatus.Continue;
                    }
                    bool incomplete = agent.pathPending || agent.hasPath &&
                        (agent.pathStatus != NavMeshPathStatus.PathComplete || !OwnsPath);
                    Release();
                    if (incomplete || !AtPost(job, feet, counter)) {
                        RejectCandidate(job);
                        return TaskStatus.Continue;
                    }
                } else if (!AtPost(job, feet, counter)) {
                    arrived = false;
                    var slot = SlotFor(job);
                    var candidate = candidateIndex == 0 ? Point(slot) : AlternatePositions.For(slot)[candidateIndex - 1];
                    if (!FestivalPost.TryRoute(job, npc, agent, candidate, counter, out var target, out var path)) {
                        RejectCandidate(job);
                        return TaskStatus.Continue;
                    }
                    // Sampling must never move or enlarge the clerk's attendance circle.
                    Post = job.Serves ? candidate : target;
                    if (!AtPost(job, feet, counter)) {
                        if (!Walk(job, target, path)) RejectCandidate(job);
                        return TaskStatus.Continue;
                    }
                }

                arrived = true;
                failures = 0;
                if (job.Serves) {
                    next = Time.time + .5f;
                    // Face the customer from the post actually reached.
                    if (job.RegisterId == WorkRoster.SeedMarket) counter.x -= 1.19f;
                    GroupGathering.Face(npc, counter);
                    TryCleaning();
                    return TaskStatus.Continue;
                }

                // Productive residents still use the game's own resource selector.
                next = Time.time + 1;
                if (NativeWork) return TaskStatus.Failure;
                if (Time.time < nextStroll) return TaskStatus.Continue;
                bool strollDue = nextStroll > 0;
                nextStroll = Time.time + random.Next(8, 23);
                if (strollDue && random.Next(5) >= 3) {
                    float angle = (float)(random.NextDouble() * 2 * Math.PI);
                    var nearby = Post.Value + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * .8f;
                    if (FestivalPost.TryRoute(job, npc, agent, nearby, counter, out var stroll, out var path) &&
                        (stroll - Post.Value).sqrMagnitude <= 4f)
                        Walk(job, stroll, path);
                }
                return TaskStatus.Continue;
            }

            bool AtPost(Shift job, Vector3 feet, Vector3 counter)
            {
                if (!Post.HasValue) return false;
                if (job.Serves) return AtCounter(npc, job, feet, counter);
                return (feet - Post.Value).sqrMagnitude <= 4f &&
                    SpeakerPerception.SameWorkFloor(feet, Post.Value) && FestivalPost.Clear(job, npc, feet, counter);
            }

            bool Walk(Shift job, Vector3 target, NavMeshPath path)
            {
                if (path == null || path.status != NavMeshPathStatus.PathComplete || !agent.SetPath(path)) return false;
                if (job.Serves && agent.stoppingDistance > .05f) {
                    previousDistance = agent.stoppingDistance;
                    agent.stoppingDistance = .05f;
                    PrecisionWalk = true;
                }
                agent.isStopped = false;
                destination = target;
                walking = true;
                arrived = false;
                next = Time.time + .5f;
                deadline = Time.time + (job.RegisterId == WorkRoster.SeedMarket ? 90 : 60);
                return true;
            }

            void ForgetPost()
            {
                arrived = blocked = false;
                nextStroll = 0;
                Post = null;
                candidateIndex = 0;
            }

            void RejectCandidate(Shift job)
            {
                // At most one candidate path per decision. Apply the existing
                // backoff after a complete sweep, including a failed SetPath.
                arrived = false;
                Post = null;
                if (candidateIndex < AlternatePositions.For(SlotFor(job)).Length) {
                    candidateIndex++;
                    next = Time.time + .25f;
                } else {
                    candidateIndex = 0;
                    next = Time.time + (++failures >= 3 ? 60 : 5);
                }
            }
        }

        internal static bool Solo => installed && !MultiplayerSession.IsConnected && InputDevicesManager.Instance &&
            InputDevicesManager.Instance.playerMode == PlayerMode.single;

        static bool Ordinary(NPCController npc, out Duty duty) => Duties.TryGetValue(npc, out duty) &&
            duty.Enrolled && duty.Tree != null && ReferenceEquals(duty.Tree, ActiveTree.GetValue(npc));

        // Resource work, sleep and route recovery can all return to the selector.
        // Gate its hunger decision before it chooses either home or tavern.
        [HarmonyPatch(typeof(NPCController), "<GetEatTree>b__186_0")]
        static class Meal
        {
            static void Postfix(NPCController __instance, ref bool __result)
            {
                if (__result && Solo && DayNightCycle.Instance && Ordinary(__instance, out var duty) &&
                    duty.OnDuty) __result = false;
            }
        }

        // Keep the native random choice, home fallback, capacity and single release owner.
        // Only intercept reservation attempts in the two discretionary branches.
        [HarmonyPatch]
        static class Admission
        {
            static IEnumerable<System.Reflection.MethodBase> TargetMethods()
            {
                yield return AccessTools.Method(Npc, "<GetEatTree>b__186_1");
                yield return AccessTools.Method(Npc, "<GetRelaxTree>b__198_0");
            }

            static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, System.Reflection.MethodBase original)
            {
                foreach (var code in instructions) {
                    if (!code.Calls(AccessTools.Method(typeof(Reservable), "Reserve"))) { yield return code; continue; }
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return CodeInstruction.Call(typeof(Admission),
                        original.Name == "<GetRelaxTree>b__198_0" ? nameof(ReserveLeisure) : nameof(Reserve));
                }
            }

            // Keep the seed pre-commute guard and protect active service from new outings.
            static bool ReserveLeisure(Reservable place, NPCController npc) =>
                !(Solo && DayNightCycle.Instance && Ordinary(npc, out var duty) && duty.DeferLeisure()) && Reserve(place, npc);

            static bool Reserve(Reservable place, NPCController npc)
            {
                if (!place) return false;
                if (!Solo || !Ordinary(npc, out var duty) || !DayNightCycle.Instance) return place.Reserve();
                duty.Seat = null;
                var marker = place.transform.position;
                foreach (var pair in Shops) {
                    if (!pair.Key.Contains("Storefront Inn Variant")) continue;
                    var point = Point(pair.Value[0]);
                    if ((marker - point).sqrMagnitude > 225 || !SpeakerPerception.SameInterior(marker, point)) continue;
                    int minute = Minute;
                    if (!pair.Value.Any(s => WorkRoster.Active(s, minute)) ||
                        !pair.Value.Any(s => WorkRoster.Active(s, (minute + 45) % 1440))) return false;
                    if (!Staffed(pair.Key) || !place.Reserve()) return false;
                    duty.Seat = place;
                    duty.Inn = pair.Key;
                    return true;
                }
                return place.Reserve();
            }
        }

        static TradeContextMenu Counter(string id) =>
            UnityEngine.Object.FindObjectsOfType<TradeContextMenu>().FirstOrDefault(counter =>
                counter.isActiveAndEnabled && counter.GetComponent<Saveable>()?.SaveIdentification == id);

        static bool Staffed(string id)
        {
            var counter = Counter(id);
            return counter && TryShop(id, counter.transform.position, out bool open, out _) && open;
        }

        [HarmonyPatch]
        static class Arrival
        {
            static IEnumerable<System.Reflection.MethodBase> TargetMethods()
            {
                yield return AccessTools.Method(Npc, "GetEatTree");
                yield return AccessTools.Method(Npc, "GetRelaxTree");
            }

            // Only after successful navigation. A failed path handles its own release.
            static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                bool inserted = false;
                var loop = AccessTools.Method(typeof(BehaviorTreeBuilderExtensions), "PerformActionLoop");
                foreach (var code in instructions) {
                    if (code.Calls(loop)) code.operand = AccessTools.Method(typeof(Arrival), nameof(Relax));
                    yield return code;
                    if (inserted || !(code.operand is System.Reflection.MethodInfo method) ||
                        method.DeclaringType != typeof(BehaviorTreeBuilderExtensions) ||
                        (method.Name != "NavigateToTarget" && method.Name != "NavigateToBbTarget")) continue;
                    inserted = true;
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return CodeInstruction.Call(typeof(Arrival), nameof(Check));
                }
            }

            static BehaviorTreeBuilder Relax(BehaviorTreeBuilder builder, string name,
                _Mirthwood.Scripts.Demo.Combat.Character actor, string animation, float duration) =>
                builder.AddNode(new RelaxLoop { Name = name, Character = actor, AnimationName = animation, time = duration });

            static BehaviorTreeBuilder Check(BehaviorTreeBuilder builder, NPCController npc) =>
                builder.Condition(() => Admit(npc));

            static bool Admit(NPCController npc)
            {
                if (!Solo || !Ordinary(npc, out var duty) || !duty.Seat) return true;
                var seat = duty.Seat;
                duty.Seat = null;
                if (SpeakerPerception.SameInterior(npc.transform.position, seat.transform.position) &&
                    Staffed(duty.Inn)) return true;
                // Failing here skips the native success branch, including its release.
                seat.Release();
                return false;
            }
        }

        static bool Serving(Shift shift, Vector3 counter, NPCController[] residents) =>
            Present(shift, counter, Unique(shift, residents));

        static NPCController Unique(Shift shift, NPCController[] residents)
        {
            NPCController worker = null;
            foreach (var npc in residents) {
                if (!npc || npc.CharacterInfo?.id != shift.ResidentId) continue;
                if (worker) return null;
                worker = npc;
            }
            return worker;
        }

        static bool Present(Shift shift, Vector3 counter, NPCController worker)
        {
            if (!Safe(worker) || !worker.HasAuthority || string.IsNullOrEmpty(Plugin.Owner(worker))) return false;
            if (worker.enabled) {
                if (!Ordinary(worker, out var duty) || duty.Assignment != shift) return false;
                if (!duty.Post.HasValue || !FestivalPost.Clear(shift, worker, duty.Post.Value, counter))
                    return WorkingAtAnvil(worker, shift, counter);
            } else if (shift.ResidentId != "41e8f724-3eca-486a-9910-a108e4b51bcb" &&  // Clifford
                       shift.ResidentId != "92f14ad3-3d00-414b-a341-0d3316c6e7b1") return false; // Clayton
            return AtCounter(worker, shift, worker.transform.position, counter) ||
                WorkingAtAnvil(worker, shift, counter);
        }

        static bool WorkingAtAnvil(NPCController worker, Shift shift, Vector3 counter)
        {
            Vector3 anvil;
            if (shift.ResidentId == "92f14ad3-3d00-414b-a341-0d3316c6e7b1" &&
                shift.RegisterId == "Brightoak-Storefront Base Blacksmith-67355")
                anvil = new Vector3(-201.0964f, .006f, -151.7927f);
            else if (shift.ResidentId == "c86259bd-b51b-4592-b030-2ecf9e7ca040" &&
                shift.RegisterId == "Lonely Plains-Storefront Base Blacksmith-fa74c")
                anvil = new Vector3(534.7658f, 3.007f, -136.8201f);
            else return false;

            if (!WorkRoster.Active(shift, Minute) || worker.CharacterInfo.name?.Trim() != shift.Name ||
                Mathf.Abs(counter.y - anvil.y) > 1f) return false;
            counter.y = anvil.y;
            var feet = worker.transform.position;
            var delta = anvil - feet;
            if ((counter - anvil).sqrMagnitude > .0225f || Mathf.Abs(delta.y) > .35f ||
                delta.sqrMagnitude > 4.41f || Mathf.Abs(delta.x) < .9f || Mathf.Abs(delta.z) > .6f ||
                worker.DataContainer.data.FacingDirection.x * delta.x <= 0 ||
                !SpeakerPerception.SameWorkFloor(feet, anvil)) return false;

            // The shared rig has a downward tool stroke, no distinct smithing clip.
            // Observe it only at the loaded anvil. Never initiate a mining action.
            var body = worker.Visuals?.Data?.SkeletonAnimation;
            if (!body || !body.isActiveAndEnabled) return false;
            var stroke = body.AnimationState?.GetCurrent(0);
            if (stroke?.Animation?.Name != "actionMine" || stroke.TimeScale <= 0 ||
                (!stroke.Loop && stroke.IsComplete)) return false;
            foreach (var hit in Physics.OverlapSphere(anvil + Vector3.up * .4f, .2f,
                Physics.AllLayers, QueryTriggerInteraction.Collide)) {
                var station = hit.GetComponent<Station>();
                if (station && station.gameObject.name == "Anvil" && station.gameObject.activeInHierarchy &&
                    (station.transform.position - anvil).sqrMagnitude < .01f)
                    return ClearPost(worker, feet, counter);
            }
            return false;
        }

        // The register origin may be embedded in furniture or above the floor.
        // Check the assigned spot, then the clear space above the customer edge.
        static bool AtCounter(NPCController worker, Shift shift, Vector3 feet, Vector3 counter)
        {
            var post = worker.enabled && Duties.TryGetValue(worker, out var duty) ? duty.PositionFor(shift) : Point(shift);
            if ((feet - post).sqrMagnitude > .16f || Mathf.Abs(counter.y - feet.y) > 1.15f) return false;
            counter.y = post.y;
            if ((post - counter).sqrMagnitude > 4.84f || !SpeakerPerception.SameWorkFloor(feet, post) ||
                !SpeakerPerception.SameWorkFloor(post, counter)) return false;

            return worker.enabled && (post - Point(CounterSlot(worker, shift))).sqrMagnitude > .000001f
                ? FestivalPost.Clear(shift, worker, feet, counter)
                : ClearPost(worker, feet, counter);
        }

        internal static bool ClearPost(NPCController worker, Vector3 feet, Vector3 counter)
        {
            foreach (var obstacle in Physics.OverlapCapsule(feet + Vector3.up * .38f, feet + Vector3.up * 1.1f,
                .32f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) {
                if (obstacle.GetComponentInParent<NPCController>() != worker) return false;
            }
            var ray = counter - feet;
            if (ray.magnitude <= .3f) return false;
            foreach (var hit in Physics.RaycastAll(feet + Vector3.up * 1.4f, ray.normalized, ray.magnitude - .3f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) {
                if (!hit.collider.GetComponentInParent<Character>()) return false;
            }
            return true;
        }

        static string Stamp(int minute) => $"{minute / 60:00}:{minute % 60:00}";

        internal static string Hours(Shift[] shifts)
        {
            var ranges = new List<string>();
            int start = shifts[0].Start, end = shifts[0].End;
            foreach (var s in shifts.Skip(1)) {
                if (s.Start > end) {
                    ranges.Add(Stamp(start) + "–" + Stamp(end));
                    start = s.Start;
                }
                end = Math.Max(end, s.End);
            }
            ranges.Add(Stamp(start) + "–" + Stamp(end));
            return string.Join(", ", ranges);
        }

        internal static IEnumerable<Shift[]> LocalShops(string town, int day) =>
            Shops.Values.Where(shifts => shifts[0].Town == town)
                .Select(shifts => shifts.Where(s => WorkRoster.Scheduled(s, day)).ToArray())
                .Where(shifts => shifts.Length != 0);

        internal static string PostedHours(string id) =>
            Shops.TryGetValue(id, out var shifts) ? Hours(shifts) : null;

        internal static bool TryShop(string registerId, Vector3 counterPosition, out bool canTrade, out string hoursAndStatus)
        {
            canTrade = false;
            hoursAndStatus = null;
            if (!Solo || registerId == null || !Shops.TryGetValue(registerId, out var shifts)) return false;
            string status = "Closed";
            if (DayNightCycle.Instance && SaveMaster.IsSlotLoaded()) {
                int minute = Minute, day = Today;
                NPCController[] residents = null;
                foreach (var s in shifts) {
                    if (!WorkRoster.Scheduled(s, day) || !WorkRoster.Active(s, minute)) continue;
                    status = "No one serving";
                    if (residents == null) residents = UnityEngine.Object.FindObjectsOfType<NPCController>();
                    if (!Serving(s, counterPosition, residents)) continue;
                    status = "Open";
                    canTrade = true;
                    break;
                }
            }
            hoursAndStatus = Hours(shifts) + " · " + status;
            return true;
        }
    }
}
