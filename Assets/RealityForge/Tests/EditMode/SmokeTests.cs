using NUnit.Framework;
using RealityForge.Core;

namespace RealityForge.Tests.EditMode
{
    public class SmokeTests
    {
        [Test]
        public void TestAssemblyRunsAndSeesCore()
        {
            Assert.That(RealityForgeInfo.ProductName, Is.Not.Empty);
        }
    }
}
