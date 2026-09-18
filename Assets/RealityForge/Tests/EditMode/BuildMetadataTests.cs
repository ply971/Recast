using NUnit.Framework;
using RealityForge.Core;

namespace RealityForge.Tests.EditMode
{
    public class BuildMetadataTests
    {
        [Test]
        public void ParsesBuildScriptJson()
        {
            const string json = "{\"gitCommit\":\"a1b2c3d4e5f60718293a4b5c6d7e8f9012345678\",\"version\":\"0.1.0\",\"buildDate\":\"2026-09-19T10:00:00Z\",\"dirty\":false}";
            var m = BuildMetadata.Parse(json);
            Assert.That(m.version, Is.EqualTo("0.1.0"));
            Assert.That(m.ShortHash, Is.EqualTo("a1b2c3d"));
            Assert.That(m.buildDate, Is.EqualTo("2026-09-19T10:00:00Z"));
        }

        [Test]
        public void DirtyBuildIsMarkedInShortHash()
        {
            var m = BuildMetadata.Parse("{\"gitCommit\":\"a1b2c3d4e5f6\",\"version\":\"0.1.0\",\"buildDate\":\"x\",\"dirty\":true}");
            Assert.That(m.ShortHash, Is.EqualTo("a1b2c3d+dirty"));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("   ")]
        [TestCase("{not json")]
        public void BadInputFallsBackToDevLocalWithoutThrowing(string json)
        {
            var m = BuildMetadata.Parse(json);
            Assert.That(m.gitCommit, Is.EqualTo("dev-local"));
        }

        [Test]
        public void NonHexCommitIsNotTruncated()
        {
            var m = BuildMetadata.Parse("{\"gitCommit\":\"dev-local\",\"version\":\"0.0.0\",\"buildDate\":\"n/a\",\"dirty\":false}");
            Assert.That(m.ShortHash, Is.EqualTo("dev-local"));
        }

        [Test]
        public void CurrentNeverReturnsNull()
        {
            Assert.That(BuildMetadata.Current, Is.Not.Null);
            Assert.That(BuildMetadata.Current.ShortHash, Is.Not.Empty);
        }
    }
}
