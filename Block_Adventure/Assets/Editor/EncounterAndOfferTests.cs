using System.Linq;
using NUnit.Framework;

namespace BlockAdventure.Tests
{
    public class EncounterAndOfferTests
    {
        [Test]
        public void NewMapsRespectBudgetsAcrossEveryPossibleRoute()
        {
            bool foundLegacyMapAboveBudget = false;
            for (int seed = 0; seed < 128; seed++)
            {
                var map = MapState.GenerateRandom(seed, includeMirrorGuardian: true);
                var legacy = MapState.GenerateRandom(seed, includeMirrorGuardian: true, generationVersion: 0);
                Assert.That(map.nodes.Select(node => node.layer), Is.EqualTo(legacy.nodes.Select(node => node.layer)));
                foreach (var node in map.nodes)
                    Assert.That(node.nextNodeIds, Is.EqualTo(legacy.GetNode(node.id).nextNodeIds));
                Assert.That(map.nodes.Count(IsNormal), Is.LessThanOrEqualTo(10));
                Assert.That(map.nodes.Count(node => node.type == NodeType.Event), Is.LessThanOrEqualTo(3));
                Assert.That(map.nodes.Count(node => node.type == NodeType.Elite), Is.LessThanOrEqualTo(2));
                Assert.That(map.GetNode(0).type, Is.EqualTo(NodeType.Battle));
                Assert.That(map.GetAvailableNextNodes(), Is.EqualTo(new[] { 0 }));
                CheckRoutes(map, 0, 0, 0, 0);
                foundLegacyMapAboveBudget |= legacy.nodes.Count(IsNormal) > 10
                    || legacy.nodes.Count(node => node.type == NodeType.Event) > 3
                    || legacy.nodes.Count(node => node.type == NodeType.Elite) > 2;
            }
            Assert.That(foundLegacyMapAboveBudget, Is.True, "old saves must keep their original map generation");
        }

        static bool IsNormal(MapNode node) => node.type is NodeType.Start or NodeType.Battle;

        static void CheckRoutes(MapState map, int index, int battles, int events, int elites)
        {
            var node = map.GetNode(index);
            if (IsNormal(node)) battles++;
            if (node.type == NodeType.Event) events++;
            if (node.type == NodeType.Elite) elites++;
            Assert.That(battles, Is.LessThanOrEqualTo(4));
            Assert.That(events, Is.LessThanOrEqualTo(2));
            Assert.That(elites, Is.LessThanOrEqualTo(1));
            foreach (int next in node.nextNodeIds) CheckRoutes(map, next, battles, events, elites);
        }

        [TestCase(PlayerCharacter.Adventurer, new[] { 1, 4, 5 })]
        [TestCase(PlayerCharacter.Smith, new[] { 1, 4, 5, BlockColors.Charge })]
        [TestCase(PlayerCharacter.Alchemist, new[] { 1, 2, 3, 4, 5 })]
        public void ClassPoolsAndEventChoicesAgree(PlayerCharacter character, int[] allowed)
        {
            var actual = Enumerable.Range(BlockColors.MinEffect, BlockColors.MaxEffect)
                .Where(color => CharacterBuilds.CanOfferColor(character, color));
            Assert.That(actual, Is.EqualTo(allowed));
            Assert.That(CharacterBuilds.CanOfferColor(character, BlockColors.LineCutter), Is.True);
            foreach (var current in EventRegistry.All)
                Assert.That(current.choices.Count(choice => choice.IsAvailableFor(character)), Is.GreaterThanOrEqualTo(2));
        }

        [Test]
        public void OnlyGolemCanClearPlayerBuffsOrItsOwnDebuffs()
        {
            foreach (var profile in MonsterRegistry.GetBestiaryProfiles())
            {
                Assert.That(profile.intentPool.Contains(MonsterIntent.Dispel), Is.EqualTo(profile.codexId == "golem"));
                Assert.That(profile.intentPool.Contains(MonsterIntent.SelfCleanse), Is.EqualTo(profile.codexId == "golem"));
            }
        }
    }
}
