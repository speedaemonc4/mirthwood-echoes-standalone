using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.AI;
using _Mirthwood.Scripts.Demo;
using _Mirthwood.Scripts.Demo.Chat;
using _Mirthwood.Scripts.Demo.Triggers;
using _Mirthwood.Scripts.Demo.Weather;
using Shift = Mirthwood.Echoes.WorkRoster.Shift;

namespace Mirthwood.Echoes
{
    // The duty admits a cleaner only while a different worker actually serves.
    // A visit owns up to two table walks. The duty owns the trip back to the till.
    internal static class TavernCleaning
    {
        sealed class Table
        {
            readonly string name;
            readonly Vector3 pivot;
            internal readonly int Side;
            internal WeakReference<Visit> Owner;

            internal Table(string name, float x, float y, float z, int side = 1)
            {
                this.name = name;
                pivot = new Vector3(x, y, z);
                Side = side;
            }

            internal BoxCollider Find()
            {
                foreach (var hit in Physics.OverlapSphere(pivot, .2f, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore)) {
                    if (hit is BoxCollider top && top.name == name &&
                        (top.transform.position - pivot).sqrMagnitude < .01f) return top;
                }
                return null;
            }
        }

        // Steam 1.2.9 main-room top pivots. Side selects the surveyed north (+1)
        // or south (-1) edge, away from chair ends and stair teleports.
        static readonly Dictionary<string, Table[]> Rooms = new Dictionary<string, Table[]> {
            ["Brightoak-Storefront Inn Variant-13639"] = new[] {
                new Table("tableRoundTop", -169.415f, 1.137f, -105.887f, -1),
                new Table("tableRoundTop", -177.329f, 1.137f, -108.320f),
                new Table("tableLongTop", -165.782f, .932f, -108.025f)
            },
            ["Brightoak-Storefront Inn Variant (1)-d1dc2"] = new[] {
                new Table("tableSquare1", -138.928f, .941f, -145.984f, -1),
                new Table("tableIsoTop", -144.051f, 1.165f, -145.831f),
                new Table("tableButcher", -144.087f, .846f, -143.372f, -1)
            },
            ["Lonely Plains-Storefront Inn Variant (2)-fb9fc"] = new[] {
                new Table("tableRoundTop3", 517.041f, 4.031f, -136.235f),
                new Table("tableSquare1 (1)", 515.106f, 3.955f, -137.336f, -1),
                new Table("tableIsoTop", 518.710f, 4.179f, -139.471f)
            },
            ["Stormreach Coast-Storefront Inn Variant (2)-8d055"] = new[] {
                new Table("tableRoundTop", 948.761f, 5.193f, 142.448f, -1),
                new Table("tableRoundTop", 952.872f, 5.257f, 146.890f)
            },
            ["Ashmire-Storefront Inn Variant (2)-e3108"] = new[] {
                new Table("tableSquare1 (1)", 208.643f, 2.755f, -232.072f),
                new Table("tableRoundTop3", 215.111f, 2.831f, -231.745f),
                new Table("tableSquare1", 214.044f, 2.755f, -233.053f, -1),
                new Table("tableIsoTop", 216.780f, 2.979f, -234.981f)
            }
        };

        sealed class Visit
        {
            internal string Session;
            internal Shift Job;
            internal int Cursor;
            internal float Next, Lease, Deadline, Settle, WipeStart, Stop;
            internal Table Table;
            internal BoxCollider Top;
            internal NavMeshAgent Agent;
            internal Vector3 Stand, Contact, Home, Planted;
            internal bool Walking, Wiping, Second, Stopped;
        }

        static readonly ConditionalWeakTable<NPCController, Visit> Visits =
            new ConditionalWeakTable<NPCController, Visit>();

        internal static bool Tick(NPCController npc, Shift shift, NavMeshAgent agent, Vector3 post, Vector3 counter)
        {
            if (!npc || !npc.isActiveAndEnabled || !npc.HasAuthority || shift == null ||
                !agent || !agent.isActiveAndEnabled ||
                !agent.isOnNavMesh || agent.isOnOffMeshLink || !Rooms.TryGetValue(shift.RegisterId, out var tables)) {
                Cancel(npc);
                return false;
            }
            var visit = Visits.GetValue(npc, _ => new Visit());
            if (visit.Job != shift || visit.Session != NativeCues.Session || visit.Agent != agent) {
                if (visit.Table != null) {
                    Cancel(npc);
                    return false;
                }
                visit.Session = NativeCues.Session;
                visit.Job = shift;
                visit.Agent = agent;
                visit.Cursor = 0;
                visit.Next = 0;
            }
            if (visit.Table == null) {
                if (Time.time < visit.Next || agent.pathPending || agent.hasPath) return false;
                visit.Next = Time.time + 5f;
                counter.y = post.y; // Same projection as the physical service check.
                if (!SpeakerPerception.SameInterior(post, npc.transform.position) ||
                    !SpeakerPerception.SameWorkFloor(post, counter)) return false;
                visit.Second = false;
                return Choose(npc, visit, tables, post, null);
            }
            if (Time.time < visit.Lease && Time.time < visit.Deadline && visit.Home == post &&
                visit.Table.Owner != null && visit.Table.Owner.TryGetTarget(out var owner) && owner == visit &&
                Continue(npc, visit)) {
                visit.Lease = Time.time + 2f;
                return true;
            }
            Cancel(npc);
            return false;
        }

        static bool Start(NPCController npc, Visit v, Table table, Vector3 home)
        {
            if (table.Owner != null && table.Owner.TryGetTarget(out var other) &&
                other.Session == v.Session && Time.time < other.Lease) return false;
            var top = table.Find();
            if (!top) return false;
            var box = top.bounds;
            var agent = v.Agent;
            var filter = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };
            // Reach diagonally along a free edge. Prefer the center, then either quarter.
            for (int i = 0; i < 3; i++) {
                float offset = i == 0 ? 0 : box.extents.x * (i == 1 ? -.5f : .5f);
                float edge = table.Side > 0 ? box.max.z : box.min.z;
                var target = new Vector3(box.center.x + offset, home.y, edge + table.Side * .55f);
                if (!NavMesh.SamplePosition(target, out var sample, .16f, filter)) continue;
                var stand = sample.position;
                var contact = new Vector3(stand.x + (offset > 0 ? -.4f : .4f), box.max.y - .04f,
                    edge - table.Side * .015f);
                contact = top.ClosestPoint(contact);
                if (!Reach(stand, contact) || !SpeakerPerception.SameInterior(home, stand) ||
                    !Free(npc, agent, top, stand, contact)) continue;

                var path = new NavMeshPath();
                if (!agent.CalculatePath(stand, path) || !Inside(path, home, stand, agent.radius) ||
                    !ReturnPath(stand, home, agent)) continue;
                v.Stopped = agent.isStopped;
                if (!agent.SetPath(path)) return false;
                v.Table = table;
                table.Owner = new WeakReference<Visit>(v);
                v.Lease = Time.time + 2f;
                v.Deadline = Time.time + 24f;
                v.Home = home;
                v.Top = top;
                v.Stand = stand;
                v.Contact = contact;
                v.Stop = agent.stoppingDistance;
                v.Walking = true;
                agent.stoppingDistance = .04f;
                agent.isStopped = false;
                return true;
            }
            return false;
        }

        static bool ReturnPath(Vector3 stand, Vector3 home, NavMeshAgent agent)
        {
            var back = new NavMeshPath();
            var filter = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };
            return NavMesh.CalculatePath(stand, home, filter, back) && Inside(back, home, home, agent.radius);
        }

        static bool Portal(Collider c) => c.GetComponentInParent<DoorTrigger>() || c.GetComponentInParent<TeleportPoint>();

        static bool Inside(NavMeshPath path, Vector3 home, Vector3 end, float radius)
        {
            if (path.status != NavMeshPathStatus.PathComplete) return false;
            var corners = path.corners;
            if (corners.Length < 2 || (corners[corners.Length - 1] - end).sqrMagnitude > .04f) return false;
            var up = Vector3.up * .8f;
            for (int i = 0; i < corners.Length; i++) {
                if (Mathf.Abs(corners[i].y - home.y) > .5f ||
                    !SpeakerPerception.SameInterior(home, corners[i])) return false;
                if (i == 0) continue;
                foreach (var c in Physics.OverlapCapsule(corners[i - 1] + up, corners[i] + up,
                    radius, Physics.AllLayers, QueryTriggerInteraction.Collide))
                    if (Portal(c)) return false;
            }
            return true;
        }

        static bool Reach(Vector3 feet, Vector3 contact)
        {
            var d = contact - feet;
            return Mathf.Abs(d.x) >= .35f && Mathf.Abs(d.x) <= .53f &&
                Mathf.Abs(d.z) <= .62f && d.y >= .8f && d.y <= 1.33f;
        }

        static bool Free(NPCController npc, NavMeshAgent agent, BoxCollider top, Vector3 feet, Vector3 contact)
        {
            if (!top || !top.enabled || !top.gameObject.activeInHierarchy || !top.bounds.Contains(contact)) return false;
            float r = Mathf.Max(.32f, agent.radius);
            float bottom = Mathf.Max(r + .04f, agent.baseOffset + r);
            float upper = Mathf.Max(bottom, agent.baseOffset + agent.height - r);
            foreach (var c in Physics.OverlapCapsule(feet + Vector3.up * bottom, feet + Vector3.up * upper,
                r, Physics.AllLayers, QueryTriggerInteraction.Collide)) {
                if (c.GetComponentInParent<NPCController>() == npc) continue;
                if (Portal(c) || !c.isTrigger && (Physics.DefaultRaycastLayers & (1 << c.gameObject.layer)) != 0) return false;
            }
            // Leave occupied reaches, candle holders and loose props alone.
            foreach (var c in Physics.OverlapCapsule(feet + Vector3.up, contact, .13f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                if (c != top && c.GetComponentInParent<NPCController>() != npc) return false;
            return true;
        }

        static bool Choose(NPCController npc, Visit v, Table[] tables, Vector3 home, Table previous)
        {
            if (!DayNightCycle.Instance || DayNightCycle.Instance.timeOfDay * 1440f + .0001f >= v.Job.End - 15)
                return false;
            for (int n = 0; n < tables.Length; n++) {
                int index = (v.Cursor + n) % tables.Length;
                if (tables[index] == previous || !Start(npc, v, tables[index], home)) continue;
                v.Cursor = (index + 1) % tables.Length;
                return true;
            }
            return false;
        }

        static bool Continue(NPCController npc, Visit v)
        {
            var agent = v.Agent;
            var feet = npc.transform.position;
            if (!SpeakerPerception.SameInterior(v.Home, feet) || agent.pathPending ||
                !v.Wiping && !Free(npc, agent, v.Top, v.Stand, v.Contact)) return false;
            if (v.Walking) {
                if (agent.isStopped || agent.hasPath && (!Owns(v) ||
                    agent.pathStatus != NavMeshPathStatus.PathComplete)) return false;
                if ((feet - v.Stand).sqrMagnitude > .0036f && agent.hasPath &&
                    agent.remainingDistance > agent.stoppingDistance) return true;
                if ((feet - v.Stand).sqrMagnitude > .0324f) return false;
                StopWalk(v);
                v.Settle = Time.time + .35f;
                v.Deadline = Time.time + 6;
                GroupGathering.Face(npc, v.Contact);
                return true;
            }
            if (agent.hasPath || (feet - v.Stand).sqrMagnitude > .0324f) return false;
            if (!v.Wiping) {
                if (Time.time < v.Settle || agent.velocity.sqrMagnitude > .0025f) return true;
                // Align the short stroke to the actual planted feet, then keep it fixed.
                v.Contact.x = feet.x + (v.Contact.x < feet.x ? -.4f : .4f);
                v.Contact = v.Top.ClosestPoint(v.Contact);
                if (!ReturnPath(feet, v.Home, agent)) return false;
                v.Planted = feet;
                v.WipeStart = Time.time;
                v.Wiping = true;
            }
            if ((feet - v.Planted).sqrMagnitude > .0025f || !Reach(feet, v.Contact) ||
                !Free(npc, agent, v.Top, feet, v.Contact)) return false;
            if (TavernWipe.Tick(npc, v.Contact)) return true;
            // The motion also returns false on rejection. Only a full stroke
            // and return (three scaled seconds) can lead straight to another table.
            if (Time.time - v.WipeStart < 3f || v.Second) return false;

            var previous = v.Table;
            Release(v);
            v.Second = true;
            return Choose(npc, v, Rooms[v.Job.RegisterId], v.Home, previous);
        }

        static bool Owns(Visit v) => v.Walking && !v.Agent.pathPending && v.Agent.hasPath &&
            (v.Agent.destination - v.Stand).sqrMagnitude < .01f;

        static void StopWalk(Visit v)
        {
            var agent = v.Agent;
            if (v.Walking && agent) {
                bool active = agent.isActiveAndEnabled && agent.isOnNavMesh && !agent.isOnOffMeshLink;
                if (active && Owns(v)) agent.ResetPath();
                if (agent.stoppingDistance == .04f) agent.stoppingDistance = v.Stop;
                if (active && v.Stopped && !agent.hasPath && !agent.pathPending) agent.isStopped = true;
            }
            v.Walking = false;
        }

        static void Release(Visit v)
        {
            if (v.Table?.Owner != null && v.Table.Owner.TryGetTarget(out var owner) && owner == v)
                v.Table.Owner = null;
            v.Table = null;
            v.Top = null;
            v.Wiping = false;
            v.Next = Time.time + 5f;
        }

        internal static void Cancel(NPCController npc)
        {
            if (ReferenceEquals(npc, null) || !Visits.TryGetValue(npc, out var v) || v.Table == null) return;
            try {
                TavernWipe.Cancel(npc);
            } finally {
                try { StopWalk(v); }
                finally { Release(v); }
            }
        }
    }
}
