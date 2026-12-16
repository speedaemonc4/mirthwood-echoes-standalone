using System;
using System.Runtime.CompilerServices;
using _Mirthwood.Scripts.Demo.Chat;
using Spine.Unity;
using UnityEngine;
using Bone = Spine.Bone;
using Object = UnityEngine.Object;

namespace Mirthwood.Echoes
{
    internal static class TavernWipe
    {
        static readonly ConditionalWeakTable<NPCController, Motion> Active =
            new ConditionalWeakTable<NPCController, Motion>();

        internal static bool Tick(NPCController npc, Vector3 contact, out bool completed)
        {
            completed = false;
            if (ReferenceEquals(npc, null)) return false;
            try {
                if (npc && Active.TryGetValue(npc, out var current)) {
                    if (current.Continue(contact, out completed)) return true;
                } else if (npc) {
                    var body = npc.Visuals?.Data?.SkeletonAnimation;
                    if (!body || !body.isActiveAndEnabled || body.Skeleton == null) return false;
                    var motion = new Motion(npc, body, contact);
                    if (!motion.Continue(contact, out completed)) return false;
                    Active.Add(npc, motion);
                    motion.Start();
                    return true;
                }
            } catch (Exception ex) { Debug.LogException(ex); }
            Cancel(npc);
            return false;
        }

        internal static void Cancel(NPCController npc)
        {
            if (ReferenceEquals(npc, null) || !Active.TryGetValue(npc, out var motion)) return;
            Active.Remove(npc);
            motion.Stop();
        }

        sealed class Motion
        {
            readonly NPCController npc;
            readonly SkeletonAnimation body;
            readonly Spine.Skeleton skeleton;
            readonly Bone shoulder, elbow, hand;
            readonly MeshRenderer actor;
            readonly Vector3 feet, contact;
            readonly float start = Time.time;
            float lastTick = Time.time;
            bool stopped, firstPass, secondPass, withdrew;
            float lastPose;
            GameObject cloth;
            SpriteRenderer fabric;
            Sprite sprite;
            Texture2D texture;

            internal Motion(NPCController npc, SkeletonAnimation body, Vector3 contact)
            {
                this.npc = npc;
                this.body = body;
                this.contact = contact;
                feet = npc.transform.position;
                actor = body.GetComponent<MeshRenderer>();
                skeleton = body.Skeleton;
                hand = skeleton.FindBone("right hand");
                elbow = hand?.Parent;
                shoulder = elbow?.Parent;
            }

            internal bool Continue(Vector3 point, out bool completed)
            {
                lastTick = Time.time;
                completed = false;
                if (point != contact || !Ready()) return false;
                if (lastTick - start < 3f) return true;

                // A late rejection must never authorize the route to chain a visit.
                completed = withdrew && lastTick - lastPose < .5f && Camera.main &&
                    cloth && fabric && fabric.enabled && sprite && fabric.sprite == sprite && texture;
                return false;
            }

            bool Ready()
            {
                return !stopped && npc && npc.isActiveAndEnabled && body && body.isActiveAndEnabled &&
                    npc.Visuals?.Data?.SkeletonAnimation == body && body.Skeleton == skeleton &&
                    actor && actor.enabled && skeleton.Data.FindAnimation("socialWave") != null &&
                    shoulder?.Data.Name == "right shoulder" && shoulder.Parent?.Data.Name == "torso" &&
                    elbow.Data.Name == "right arm" && (npc.transform.position - feet).sqrMagnitude < .0064f &&
                    npc.DataContainer.data.FacingDirection.x * (contact.x - feet.x) > .1f &&
                    body.AnimationState?.GetCurrent(0)?.Animation?.Name == "idle" &&
                    body.AnimationState.GetCurrent(1) == null;
            }

            internal void Start()
            {
                // Folded linen with a dark hem and a woven stripe. No inventory or skin slot.
                texture = new Texture2D(32, 12, TextureFormat.RGBA32, false);
                var pixels = new Color32[32 * 12];
                for (int x = 0; x < 32; x++) {
                    int bottom = 1 + (x < 6 ? 2 : x > 23 ? 1 : 0);
                    int top = 10 - Math.Abs(x - 14) / 5;
                    for (int y = bottom; y <= top; y++)
                        pixels[y * 32 + x] = x == 0 || x == 31 || y == bottom || y == top
                            ? new Color32(88, 58, 41, 255) : x == 6 || x == 8
                            ? new Color32(117, 79, 58, 255) : y < bottom + 3
                            ? new Color32(170, 135, 94, 255) : new Color32(238, 219, 174, 255);
                }
                texture.SetPixels32(pixels);
                texture.Apply(false, true);
                sprite = Sprite.Create(texture, new Rect(0, 0, 32, 12), new Vector2(.5f, .5f), 100);
                cloth = new GameObject("Echoes wiping cloth");
                cloth.layer = body.gameObject.layer;
                cloth.transform.SetParent(body.transform, false);
                fabric = cloth.AddComponent<SpriteRenderer>();
                fabric.enabled = false;
                fabric.sprite = sprite;
                body.UpdateComplete += Pose;
            }

            internal void Stop()
            {
                if (stopped) return;
                stopped = true;
                if (body) body.UpdateComplete -= Pose;
                if (cloth) { cloth.SetActive(false); Object.Destroy(cloth); }
                if (sprite) Object.Destroy(sprite);
                if (texture) Object.Destroy(texture);
            }

            void Pose(ISkeletonAnimation source)
            {
                try {
                    if (cloth && fabric && Ready() && Time.time - lastTick < .5f && Draw()) {
                        lastPose = Time.time;
                        float elapsed = lastPose - start;
                        if (elapsed >= .6f && elapsed < 1.5f) firstPass = true;
                        if (firstPass && elapsed >= 1.5f && elapsed < 2.4f) secondPass = true;
                        if (secondPass && elapsed >= 2.4f && elapsed < 3f) withdrew = true;
                        return;
                    }
                } catch (Exception ex) { Debug.LogException(ex); }
                Stop();
            }

            static Vector2 Position(Bone bone) => new Vector2(bone.WorldX, bone.WorldY);

            // Only rotate this frame's evaluated world matrices. Spine rebuilds them
            // from untouched local animation channels on its next world update.
            static void Aim(Bone bone, Vector2 from, Vector2 to, float amount)
            {
                bone.RotateWorld(Vector2.SignedAngle(from, to) * amount);
                RefreshChildren(bone);
            }

            // The next joint must see the updated wrist, not its idle position.
            static void RefreshChildren(Bone bone)
            {
                foreach (var child in bone.Children) {
                    child.UpdateWorldTransform();
                    RefreshChildren(child);
                }
            }

            bool Draw()
            {
                var camera = Camera.main;
                if (!camera) return false;
                float time = Time.time - start;
                float blend = Mathf.SmoothStep(0, 1, Mathf.Min(time, 3f - time) / .6f);
                float phase = Mathf.Clamp01((time - .6f) / 1.8f) * 4f * Mathf.PI;
                float side = Mathf.Sign(contact.x - feet.x);
                var target = contact + Vector3.right * (.105f * Mathf.Sin(phase)) + Vector3.up * .04f;

                // Project the actual table surface to the billboard, including depth.
                var root = body.transform;
                var plane = new Plane(root.forward, root.position);
                var screen = camera.WorldToScreenPoint(target);
                if (screen.z <= 0) return false;
                var ray = camera.ScreenPointToRay(screen);
                if (!plane.Raycast(ray, out float distance)) return false;
                Vector2 palm = root.InverseTransformPoint(ray.GetPoint(distance));
                var forward = (Vector2)root.InverseTransformVector(Vector3.right * side);
                Vector2 grip = forward.normalized * .055f + Vector2.down * .045f;
                // Fold at the waist for low projected edges. Follow the center of
                // the pass so the torso does not rock with each reversal.
                var torso = shoulder.Parent;
                float drop = Position(shoulder).y - palm.y;
                float lean = Mathf.Clamp(13f + drop * 67f, 0, 80);
                torso.RotateWorld(-Mathf.Sign(forward.x) * lean * blend);
                RefreshChildren(torso);

                Vector2 origin = Position(shoulder);
                Vector2 upper = Position(elbow) - origin;
                Vector2 lower = Position(hand) - Position(elbow);
                Vector2 reach = palm - grip - origin;
                float a = upper.magnitude, b = lower.magnitude;
                if (a < .01f || b < .01f || blend >= 1f &&
                    (reach.magnitude > a + b + .10f || reach.magnitude < Mathf.Abs(a - b))) {
                    torso.RotateWorld(Mathf.Sign(forward.x) * lean * blend);
                    RefreshChildren(torso);
                    return false;
                }

                // A small forward shoulder glide at the limit of the reach.
                float glide = Mathf.Clamp(reach.magnitude - a - b + .006f, 0, .106f);
                Vector2 offset = reach.normalized * glide;
                shoulder.WorldX += offset.x * blend;
                shoulder.WorldY += offset.y * blend;
                reach -= offset;

                // Two-link elbow solution with a slight bend even at full extension.
                float r = Mathf.Clamp(reach.magnitude, Mathf.Abs(a - b) + .001f, a + b - .001f);
                float along = (a * a + r * r - b * b) / (2 * r);
                Vector2 axis = reach.normalized;
                Vector2 bend = new Vector2(axis.y, -axis.x) * Mathf.Sign(forward.x);
                Vector2 joint = axis * along + bend * Mathf.Sqrt(Mathf.Max(0, a * a - along * along));
                Aim(shoulder, upper, joint, blend);
                Aim(elbow, Position(hand) - Position(elbow), axis * r - joint, blend);
                Aim(hand, new Vector2(hand.A, hand.C), grip, blend);

                Vector2 finger = new Vector2(hand.A, hand.C).normalized * grip.magnitude;
                cloth.transform.localPosition = Position(hand) + finger;
                cloth.transform.localScale = new Vector3(side, .85f + .1f * Mathf.Cos(phase), 1);
                cloth.transform.localRotation = Quaternion.Euler(0, 0, -side * (1 - blend) * 48);
                fabric.sortingLayerID = actor.sortingLayerID;
                fabric.sortingOrder = actor.sortingOrder + 1;
                fabric.color = new Color(1, 1, 1, Mathf.Clamp01(blend * 4));
                fabric.enabled = true;
                return true;
            }
        }
    }
}
