using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace Tests.EditMode
{
    public sealed class NpcRetreatProgressTests
    {
        private static object NewTracker() => Activator.CreateInstance(
            Type.GetType("NPC.NpcRetreatProgress, Assembly-CSharp", true), true);
        private static bool Advance(object tracker, Vector3 owner, Vector3 target, float dt, bool retreatIntent = false) =>
            (bool)tracker.GetType().GetMethod("Update", BindingFlags.Instance | BindingFlags.Public)
                .Invoke(tracker, new object[] { owner, target, dt, 0.45f, 0.1f, 1.5f, retreatIntent });
        private static void Reset(object tracker, Vector3 owner, Vector3 target) =>
            tracker.GetType().GetMethod("Reset").Invoke(tracker, new object[] { owner, target });

        [Test]
        public void FleeingWithoutGainingDistanceEventuallyStops()
        {
            var tracker = NewTracker();
            Reset(tracker, Vector3.zero, Vector3.forward * 2f);
            for (int i = 1; i <= 14; i++)
                Assert.That(Advance(tracker, Vector3.back * (i * 0.1f), Vector3.forward * (2f - i * 0.1f), 0.1f), Is.False);
            Assert.That(Advance(tracker, Vector3.back * 1.5f, Vector3.forward * 0.5f, 0.1f), Is.True);
        }

        [Test]
        public void BlockedRetreatIsBoundedEvenWhenPositionDoesNotChange()
        {
            var tracker = NewTracker();
            Reset(tracker, Vector3.zero, Vector3.forward * 2f);
            for (int i = 0; i < 14; i++)
                Assert.That(Advance(tracker, Vector3.zero, Vector3.forward * 2f, 0.1f, true), Is.False);
            Assert.That(Advance(tracker, Vector3.zero, Vector3.forward * 2f, 0.1f, true), Is.True);
        }

        [Test]
        public void SuccessfulRetreatAndSidewaysMovementDoNotTriggerLimit()
        {
            var tracker = NewTracker();
            Reset(tracker, Vector3.zero, Vector3.forward * 2f);
            for (int i = 1; i <= 40; i++)
                Assert.That(Advance(tracker, Vector3.back * (i * 0.1f), Vector3.forward * 2f, 0.1f), Is.False);
            Reset(tracker, Vector3.zero, Vector3.forward * 2f);
            for (int i = 1; i <= 30; i++)
                Assert.That(Advance(tracker, Vector3.right * (i * 0.1f), Vector3.right * (i * 0.1f) + Vector3.forward * 2f, 0.1f), Is.False);
        }
    }
}
