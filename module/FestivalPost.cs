using UnityEngine;
using UnityEngine.AI;
using _Mirthwood.Scripts.Demo.Chat;
using _Mirthwood.Scripts.Demo.Combat;
using _Mirthwood.Scripts.Runtime.Demo.Utils;
using Shift = Mirthwood.Echoes.WorkRoster.Shift;

namespace Mirthwood.Echoes
{
    // The duty owns selection and movement. Check one proposed workplace at a
    // time, without replacing a path or changing any character or scenery.
    internal static class FestivalPost
    {
        internal static bool TryRoute(Shift shift, NPCController worker, NavMeshAgent agent,
            Vector3 candidate, Vector3 counter, out Vector3 post, out NavMeshPath path)
        {
            post = default;
            path = null;
            if (!agent || !agent.isActiveAndEnabled || !agent.isOnNavMesh || agent.isOnOffMeshLink ||
                !Clear(shift, worker, candidate, counter)) return false;

            bool primary = (candidate - Authored(ResidentSchedule.CounterSlot(worker, shift))).sqrMagnitude < .000001f;
            float radius = primary ? (shift.Serves ? .32f : .75f) : .16f;
            if (!NavMesh.SamplePosition(candidate, out var hit, radius, agent.areaMask) ||
                (hit.position - candidate).sqrMagnitude > radius * radius ||
                !SpeakerPerception.SameWorkFloor(candidate, hit.position) ||
                (!primary && !shift.Serves && !LoadedFloor(hit.position)) ||
                !Clear(shift, worker, hit.position, counter)) return false;

            var route = new NavMeshPath();
            if (!agent.CalculatePath(hit.position, route) || route.status != NavMeshPathStatus.PathComplete)
                return false;
            post = hit.position;
            path = route;
            return true;
        }

        static Vector3 Authored(Shift shift) => new Vector3(shift.X, shift.Y, shift.Z);

        internal static bool Clear(Shift shift, NPCController worker, Vector3 post, Vector3 counter)
        {
            if (shift == null || !shift.HasTarget || !worker || !worker.gameObject.activeInHierarchy ||
                worker.CharacterInfo?.id != shift.ResidentId) return false;

            // Verify the actual worker above before resolving the assigned side and sibling spacing.
            if (shift.Serves) shift = ResidentSchedule.CounterSlot(worker, shift);
            var origin = Authored(shift);
            if (!shift.Serves) return AtWorkplace(shift, worker, origin, post);
            if (!SpeakerPerception.SameWorkFloor(origin, post)) return false;

            if (Mathf.Abs(post.y - origin.y) > .8f || Mathf.Abs(counter.y - post.y) > 1.15f) return false;
            counter.y = post.y;
            var side = post - counter;
            var usual = origin - counter;
            if (side.sqrMagnitude <= .09f || side.sqrMagnitude > 4.84f ||
                side.x * usual.x + side.z * usual.z <= 0 ||
                !SpeakerPerception.SameWorkFloor(post, counter)) return false;

            // Keep simultaneous staff apart even before the other seller arrives.
            foreach (var other in WorkRoster.Shifts) {
                if (other.RegisterId != shift.RegisterId || other.ResidentId == shift.ResidentId ||
                    shift.RegisterId == WorkRoster.SeedMarket || other.End <= shift.Start || shift.End <= other.Start)
                    continue;
                float x = post.x - other.X, z = post.z - other.Z;
                if (x * x + z * z < .85f * .85f) return false;
            }
            // The normal handover ray ends short of the till. For a new stand,
            // also look outward from the till so a thin partition cannot hide
            // inside that last gap. The till itself can be inside furniture.
            return ResidentSchedule.ClearPost(worker, post, counter) &&
                ((post - origin).sqrMagnitude <= .32f * .32f || Unobstructed(counter, side));
        }

        static bool AtWorkplace(Shift shift, NPCController worker, Vector3 origin, Vector3 post)
        {
            // A global baked mesh can still exist while local scenery is unloaded.
            // Preserve the original sample window for ordinary long commutes.
            var surveyed = AlternatePositions.Origin(shift);
            bool relocated = surveyed.x != origin.x || surveyed.z != origin.z;
            if ((relocated || (post - origin).sqrMagnitude > .75f * .75f) && !LoadedFloor(post)) return false;
            if (relocated) {
                // Keep the first attempt at the original marker. A separate
                // outdoor work area must have its own loaded ground and floor.
                if ((post - surveyed).sqrMagnitude < (post - origin).sqrMagnitude) origin = surveyed;
                if (SpeakerPerception.SameInterior(origin, origin) || !OnTerrain(origin)) return false;
            } else if (Mathf.Abs(post.y - origin.y) > .8f) {
                // Only surveyed outdoor jobs supply a corrected reference height.
                origin = surveyed;
                if (SpeakerPerception.SameInterior(post, post)) return false;
            }
            if (!SpeakerPerception.SameWorkFloor(origin, post)) return false;
            var delta = post - origin;
            if (delta.x * delta.x + delta.z * delta.z > 16f || Mathf.Abs(delta.y) > .8f) return false;
            foreach (var obstacle in Physics.OverlapCapsule(post + Vector3.up * .38f, post + Vector3.up * 1.1f,
                .32f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) {
                if (obstacle.GetComponentInParent<NPCController>() != worker) return false;
            }

            // Cast out from the work marker. A marker embedded in a decoration
            // may still have clear standing room beside it, but not across a wall.
            return Unobstructed(origin, delta);
        }

        static bool Unobstructed(Vector3 origin, Vector3 delta)
        {
            if (delta.sqrMagnitude < .000001f) return true;
            foreach (var hit in Physics.RaycastAll(origin + Vector3.up * 1.4f, delta.normalized, delta.magnitude,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) {
                if (!hit.collider.GetComponentInParent<Character>()) return false;
            }
            return true;
        }

        static bool LoadedFloor(Vector3 post) => SpeakerPerception.SameInterior(post, post) || OnTerrain(post);

        static bool OnTerrain(Vector3 post)
        {
            float? ground = TerrainHelper.GetTerrainHitPoint(post);
            return ground.HasValue && Mathf.Abs(post.y - ground.Value) <= .8f;
        }
    }
}
