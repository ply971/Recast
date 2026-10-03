using System.Collections;
using UnityEngine;

namespace RealityForge.SimLab
{
    /// <summary>
    /// Scripted things a tester does with the phone and the objects in the virtual room. Each action is a coroutine,
    /// so a PlayMode test can yield it directly and the editor can run it on the room. Poses are in room coordinates.
    /// </summary>
    public static class SimLabActions
    {
        /// <summary>Moves the phone smoothly to a pose, like a person walking and turning.</summary>
        public static IEnumerator MovePhone(Vector3 position, Quaternion rotation, float seconds)
        {
            if (!SimLabRoom.TryGetPhonePose(out var start)) yield break;
            for (var t = 0f; t < seconds; t += Time.deltaTime)
            {
                var k = Ease(t / seconds);
                SimLabRoom.TrySetPhonePose(Vector3.Lerp(start.position, position, k), Quaternion.Slerp(start.rotation, rotation, k));
                yield return null;
            }

            SimLabRoom.TrySetPhonePose(position, rotation);
        }

        /// <summary>
        /// The scan the app asks for: from the start pose, slowly left, right and back, while looking at the desk.
        /// </summary>
        public static IEnumerator ScanDesk(Pose start, float halfWidth = 0.45f, float seconds = 8f)
        {
            var target = new Vector3(0f, start.position.y - 0.47f, start.position.z + 0.7f);
            var left = start.position + Vector3.left * halfWidth;
            var right = start.position + Vector3.right * halfWidth;
            var leg = seconds / 4f;
            yield return MovePhone(left, Quaternion.LookRotation(target - left), leg);
            yield return MovePhone(right, Quaternion.LookRotation(target - right), leg * 2f);
            yield return MovePhone(start.position, start.rotation, leg);
        }

        /// <summary>Slides an object across the surface to a new spot, like a hand moving it.</summary>
        public static IEnumerator MoveObject(SimLabObject obj, Vector3 position, float seconds)
        {
            var from = obj.transform.position;
            for (var t = 0f; t < seconds; t += Time.deltaTime)
            {
                obj.transform.position = Vector3.Lerp(from, position, Ease(t / seconds));
                yield return null;
            }

            obj.transform.position = position;
        }

        /// <summary>Turns an object in place about the vertical axis.</summary>
        public static IEnumerator RotateObject(SimLabObject obj, float degrees, float seconds)
        {
            var from = obj.transform.rotation;
            var to = Quaternion.Euler(0f, degrees, 0f) * from;
            for (var t = 0f; t < seconds; t += Time.deltaTime)
            {
                obj.transform.rotation = Quaternion.Slerp(from, to, Ease(t / seconds));
                yield return null;
            }

            obj.transform.rotation = to;
        }

        /// <summary>
        /// Stands the occluder between the phone and the object for a while, then parks it again. The object itself
        /// does not move, so the same stable ID must come back.
        /// </summary>
        public static IEnumerator Occlude(SimLabRoom room, SimLabObject obj, float seconds)
        {
            var board = room.Find("occluder");
            if (board == null || !SimLabRoom.TryGetPhonePose(out var phone)) yield break;
            var parked = board.transform.position;
            var parkedRotation = board.transform.rotation;

            var toPhone = phone.position - obj.Center;
            toPhone.y = 0f;
            toPhone.Normalize();
            board.transform.position = obj.transform.position + toPhone * (Mathf.Max(obj.Size.x, obj.Size.z) * 0.5f + 0.06f);
            board.transform.rotation = Quaternion.LookRotation(toPhone);
            yield return new WaitForSeconds(seconds);

            board.transform.SetPositionAndRotation(parked, parkedRotation);
        }

        /// <summary>
        /// The player turns away from the desk (towards the room behind them), holds, and turns back to the pose they
        /// started from. Nothing on the desk moves, so nothing should be lost.
        /// </summary>
        public static IEnumerator LookAway(float holdSeconds, float turnSeconds = 1f)
        {
            if (!SimLabRoom.TryGetPhonePose(out var start)) yield break;
            var away = Quaternion.Euler(10f, 180f, 0f);
            yield return MovePhone(start.position, away, turnSeconds);
            yield return new WaitForSeconds(holdSeconds);
            yield return MovePhone(start.position, start.rotation, turnSeconds);
        }

        /// <summary>Takes the object out of the room while the phone looks at it, like a hand lifting it out of view.</summary>
        public static void Remove(SimLabObject obj) => obj.gameObject.SetActive(false);

        static float Ease(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }
    }
}
