using NUnit.Framework;
using UnityEngine.TestTools.Constraints;

namespace RealityForge.Tests.PlayMode
{
    /// <summary>
    /// Allocation checks that work in Unity. GC.GetAllocatedBytesForCurrentThread always returns 0 in the editor's
    /// Mono runtime (measured 2026-09-30), so tests built on it passed without measuring anything. Unity's constraint
    /// counts GC.Alloc samples while the code runs.
    /// </summary>
    static class AllocationAssert
    {
        public static void None(TestDelegate code, string message = null) =>
            Assert.That(code, NUnit.Framework.Is.Not.AllocatingGCMemory(), message);
    }
}
