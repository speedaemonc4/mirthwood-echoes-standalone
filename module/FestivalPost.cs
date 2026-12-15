using UnityEngine;
using UnityEngine.AI;
using _Mirthwood.Scripts.Demo.Combat;

namespace Mirthwood.Echoes
{
    internal static class FestivalPost
    {
        // The flower pot can block the handover even with a complete walk to the
        // usual post. Use the loaded decoration, since festival layouts vary.
        internal static Vector3 Resolve(WorkRoster.Shift shift, Vector3 authored)
        {
            if (shift.RegisterId != "Brightoak-Storefront General Variant-be514" ||
                shift.ResidentId != "1e4458b5-3626-4487-8030-f7ce3bf95cc2") return authored;

            var counter = new Vector3(-167.010f, authored.y, -126.339f);
            foreach (var hit in Sightline(authored, counter)) {
                if (hit.collider.gameObject.name != "flowerPotRed") continue;

                // Along the front of the table, between the display and the pot.
                // Leave Bentley's west post and the south customer approach free.
                if (TryPost(counter, 1.20f, out var post) ||
                    TryPost(counter, .65f, out post) ||
                    TryPost(counter, -.55f, out post)) return post;
                break;
            }
            return authored;
        }

        static bool TryPost(Vector3 counter, float offset, out Vector3 post)
        {
            var target = counter + new Vector3(offset, 0, -.05f);
            post = target;
            if (!NavMesh.SamplePosition(target, out var sample, .12f, NavMesh.AllAreas)) return false;
            post = sample.position;

            // Passing characters must not change the chosen destination between
            // route and trade checks. AtCounter still rejects an occupied spot,
            // and the worker's own agent must find a complete route before moving.
            foreach (var obstacle in Physics.OverlapCapsule(post + Vector3.up * .38f, post + Vector3.up * 1.1f,
                .32f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) {
                if (!obstacle.GetComponentInParent<Character>()) return false;
            }
            foreach (var hit in Sightline(post, counter)) {
                if (!hit.collider.GetComponentInParent<Character>()) return false;
            }
            return true;
        }

        static RaycastHit[] Sightline(Vector3 feet, Vector3 counter)
        {
            var ray = counter - feet;
            return Physics.RaycastAll(feet + Vector3.up * 1.4f, ray.normalized, ray.magnitude - .3f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        }
    }
}
