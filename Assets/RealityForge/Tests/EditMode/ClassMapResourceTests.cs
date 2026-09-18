using System.Collections.Generic;
using NUnit.Framework;
using RealityForge.Core;

namespace RealityForge.Tests.EditMode
{
    /// <summary>
    /// The label map is generated from MLTools/classes.yaml. The Python drift check keeps the file in step with the yaml,
    /// and these tests keep what Unity loads sane.
    /// </summary>
    public class ClassMapResourceTests
    {
        [Test]
        public void GeneratedLabelMapLoadsFromResources()
        {
            var map = ClassMap.LoadFromResources();
            Assert.That(map.Count, Is.InRange(10, 20), "the plan supports 10 to 20 classes");
        }

        [Test]
        public void PriorityObjectsFromThePlanAreSupported()
        {
            var map = ClassMap.LoadFromResources();
            Assert.That(map.LabelFor(39), Is.EqualTo("bottle"));
            Assert.That(map.LabelFor(41), Is.EqualTo("cup"));
            Assert.That(map.LabelFor(73), Is.EqualTo("book"));
            Assert.That(map.LabelFor(56), Is.EqualTo("chair"));
            Assert.That(map.LabelFor(63), Is.EqualTo("laptop"));
            Assert.That(map.LabelFor(24), Is.EqualTo("backpack"));
        }

        [Test]
        public void IdsAndLabelsAreUniqueAndEveryClassHasARoleOrPuzzleUse()
        {
            var map = ClassMap.LoadFromResources();
            var ids = new HashSet<int>();
            var labels = new HashSet<string>();
            foreach (var c in map.classes)
            {
                Assert.That(ids.Add(c.id), Is.True, "duplicate id " + c.id);
                Assert.That(labels.Add(c.label), Is.True, "duplicate label " + c.label);
                Assert.That(c.roles, Is.Not.Empty, c.label + " has no roles");
            }
        }

        [Test]
        public void RolesAnswerGameQuestionsWithoutKnowingTheModel()
        {
            var map = ClassMap.LoadFromResources();
            Assert.That(map.HasRole(39, "cover"), Is.True, "a bottle can be cover");
            Assert.That(map.HasRole(41, "cover"), Is.False, "a cup cannot");
            Assert.That(map.HasRole(999, "obstacle"), Is.False, "unknown classes have no roles");
        }
    }
}
