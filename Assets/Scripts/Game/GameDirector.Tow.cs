using System.Collections;
using Beamer.Effects;
using Beamer.World;
using UnityEngine;

namespace Beamer.Game
{
    /// <summary>An empty tank: a tow truck comes at once, takes car and driver along, and after a dark moment they stand at the closest open gas station, filled up.</summary>
    public sealed partial class GameDirector
    {
        private TowTruck tow;
        private Coroutine towing;
        private float dry;

        /// <summary>From the moment the truck is on its way until the car stands at the pump.</summary>
        public bool Towing => towing != null;

        private string TowWords => Towing ? "" : police.Stars > 0 ? "Out of gas! No tow truck comes while the police are after you" : "Out of gas! Calling the tow truck...";

        private void UpdateTow(float dt)
        {
            if (Towing) { Prompt = ""; return; }
            if (OnFoot || car.Empty || changing || countdown > 0f || car.FuelFraction > 0f || police.Stars > 0) { dry = 0f; return; }
            dry += dt;
            // First it rolls out. On a long hill, or in the air, that may take a while, but not forever.
            if (dry < 0.8f || dry < 9f && car.Body.linearVelocity.magnitude > (car.GroundedWheels > 0 ? 2.5f : 0.4f)) return;
            if (Current != Activity.None) Finish(false);
            towing = StartCoroutine(Tow());
        }

        /// <summary>Whatever happened to the car in the meantime: the truck is gone and the car is free.</summary>
        private void EndTow()
        {
            if (towing != null) StopCoroutine(towing);
            towing = null;
            dry = 0f;
            if (tow != null) Destroy(tow.gameObject);
            tow = null;
            chaseCamera.Beside = null;
            if (!car.Towed) return;
            car.Towed = false;
            car.Freeze(false);
            changing = false;
            if (!GameOver) car.HoldBrakes = false;
        }

        /// <summary>How far one can drive from the car in this direction before something solid is in the way.</summary>
        private float Room(Vector3 way, float most) =>
            UnityEngine.Physics.SphereCast(car.transform.position + Vector3.up * 1.6f, 0.9f, way, out RaycastHit hit, most, 1, QueryTriggerInteraction.Ignore) && hit.rigidbody == null ? hit.distance : most;

        private IEnumerator Tow()
        {
            yield return null; // so that Towing is already true
            StopLeaving();
            BankChain();
            changing = car.Towed = car.HoldBrakes = true;
            car.Freeze(true);
            ShowBanner("TOW TRUCK INCOMING", "You ran out of gas. Sit tight, they take you to a gas station.", 3.6f, Say.Now);
            CarAudio.Honk(0f);

            // It stops in front of the car, or behind it if that is where there is room.
            Transform body = car.transform;
            Vector3 way = Vector3.ProjectOnPlane(body.forward, Vector3.up);
            if (way.sqrMagnitude < 0.01f) way = Vector3.ProjectOnPlane(body.up, Vector3.up);
            way.Normalize();
            Quaternion straight = Quaternion.LookRotation(way);
            Vector3 stood = body.position;
            if (body.up.y < 0.7f) stood.y = PoliceCar.Ground(stood) + 0.35f; // it lay on its side or its roof
            else straight = body.rotation;
            Vector3 pull = Room(way, 22f) >= Room(-way, 22f) ? way : -way, side = Vector3.Cross(Vector3.up, pull);
            float half = car.Spec.Half.z, stop = half - MoreModels.TowHook.z - 0.15f, start = -Mathf.Clamp(Room(-pull - side * 0.06f, 62f) - 2f, 16f, 60f), past = stop + 7.5f;
            tow = TowTruck.Create(transform);
            chaseCamera.Beside = pull == way ? 58f : 122f; // from the side, so that the truck can be seen
            Vector3 Lane(float along)
            {
                float t = Mathf.SmoothStep(0f, 1f, (along - stop) / (past - stop)); // only over to the middle once its tail is past the car
                return stood + pull * along - side * (3.5f * (1f - t));
            }

            // Past the car on the left, in front of it, and back up to it.
            for (float t = 0f; t < 1f; t += Time.deltaTime / 2.4f)
            {
                if (GameOver) { EndTow(); yield break; }
                body.SetPositionAndRotation(Vector3.Lerp(body.position, stood, 0.2f), Quaternion.Slerp(body.rotation, straight, 0.2f));
                float along = Mathf.Lerp(start, past, 1f - (1f - t) * (1f - t));
                tow.Stand(Lane(along), Lane(along + 1f) - Lane(along - 1f));
                yield return null;
            }
            float beep = 0f;
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.9f)
            {
                if (GameOver) { EndTow(); yield break; }
                if ((beep -= Time.deltaTime) <= 0f) { beep = 0.3f; CarAudio.Tick(1); }
                tow.Stand(stood + pull * Mathf.Lerp(past, stop, Mathf.SmoothStep(0f, 1f, t)), pull);
                yield return null;
            }

            // Up on the hook: the car turns around the axle at its far end.
            CarAudio.Thunk(0.8f);
            chaseCamera.AddShake(0.25f);
            Vector3 far = stood - pull * (half * 0.62f), arm = stood - far, across = Vector3.Cross(Vector3.up, pull);
            float ground = far.y;
            void Hang(float lift, float gone)
            {
                Quaternion tilt = Quaternion.AngleAxis(-13f * lift, across);
                Vector3 axle = far + pull * gone;
                if (gone > 0f) ground = Mathf.Lerp(ground, PoliceCar.Ground(new Vector3(axle.x, ground, axle.z)) + (stood.y - PoliceCar.Ground(stood)), 1f - Mathf.Exp(-10f * Time.deltaTime));
                axle.y = ground;
                body.SetPositionAndRotation(axle + tilt * arm, tilt * straight);
            }
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.6f)
            {
                if (GameOver) { EndTow(); yield break; }
                Hang(Mathf.SmoothStep(0f, 1f, t), 0f);
                yield return null;
            }
            CarAudio.Thunk(0.5f);

            // Off they go, and it gets dark.
            for (float t = 0f; t < 1.9f; t += Time.deltaTime)
            {
                if (GameOver) { EndTow(); yield break; }
                float gone = 3.4f * t * t;
                tow.Stand(stood + pull * (stop + gone), pull);
                Hang(1f, gone);
                Curtain = Mathf.Clamp01((t - 1.1f) / 0.7f);
                yield return null;
            }
            Curtain = 1f;
            Destroy(tow.gameObject);
            tow = null;

            // The gas station. Out in the country its ground is only built once the car is there.
            Vector3 pump = NearestPump;
            car.StartAt(pump + Vector3.up * 0.4f, Quaternion.identity);
            car.Freeze(true);
            for (float t = 0f; t < 0.9f; t += Time.unscaledDeltaTime) yield return null;
            Quaternion turn = Quaternion.identity;
            Vector3 bay = pump;
            bool fits = false;
            for (int i = 0; i < BayAcross.Length && !fits; i++)
                for (int quarter = 1; quarter >= 0 && !fits; quarter--)
                {
                    turn = Quaternion.Euler(0f, quarter * 90f, 0f);
                    bay = pump + BayAcross[i];
                    bay.y = PoliceCar.Ground(new Vector3(bay.x, pump.y, bay.z)); // under the roof
                    fits = car.Fits(bay, turn);
                }
            car.StartAt(bay + Vector3.up * 0.1f, turn);
            car.Refuel(car.FuelCapacityLiters);
            towing = null; // or EndTow would stop this very routine
            EndTow();
            CarAudio.Chime();
            ShowBanner("FILLED UP", "The tow truck dropped you off. Watch the gas gauge!", 3.4f, Say.Now);
            for (float t = 0f; t < 0.25f; t += Time.unscaledDeltaTime) yield return null;
            yield return Draw(0f);
        }

        /// <summary>Places next to the pumps, the closest first.</summary>
        private static readonly Vector3[] BayAcross =
        {
            new Vector3(0f, 0f, 3.6f), new Vector3(0f, 0f, -3.6f), new Vector3(2.8f, 0f, 0f), new Vector3(-2.8f, 0f, 0f), new Vector3(0f, 0f, 5f), new Vector3(0f, 0f, -5f),
            new Vector3(5f, 0f, 0f), new Vector3(-5f, 0f, 0f), new Vector3(6f, 0f, 4f), new Vector3(-6f, 0f, 4f), new Vector3(8f, 0f, 0f), new Vector3(-8f, 0f, 0f), Vector3.zero
        };
    }
}
