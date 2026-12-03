using NUnit.Framework;

namespace BlockAdventure.Tests
{
    public class CoopTurnBufferTests
    {
        [TestCase(0, 1)]
        [TestCase(-1, 1)]
        [TestCase(5, 5)]
        public void StartsAtValidSessionTurn(int sessionTurn, int expectedTurn)
        {
            var buffer = new CoopTurnBuffer(sessionTurn);

            Assert.That(buffer.TurnId, Is.EqualTo(expectedTurn));
            Assert.That(buffer.Current, Is.Null);
        }

        [Test]
        public void FutureResponseWaitsUntilItsTurn()
        {
            var buffer = new CoopTurnBuffer(1);
            var second = new CoopClient.ResolveData { turnId = 2, monsterHp = 50 };
            var first = new CoopClient.ResolveData { turnId = 1, monsterHp = 100 };

            Assert.That(buffer.Receive(second), Is.False);
            Assert.That(buffer.Current, Is.Null);
            Assert.That(buffer.Receive(first), Is.True);
            Assert.That(buffer.Current, Is.SameAs(first));

            buffer.Advance();

            Assert.That(buffer.TurnId, Is.EqualTo(2));
            Assert.That(buffer.Current, Is.SameAs(second));
        }

        [Test]
        public void CompletedResponseCannotBeReplayed()
        {
            var buffer = new CoopTurnBuffer(1);
            var response = new CoopClient.ResolveData { turnId = 1, battleEnd = true };
            buffer.Receive(response);
            buffer.Advance();

            Assert.That(buffer.Receive(response), Is.False);
            Assert.That(buffer.Current, Is.Null);
            Assert.That(buffer.TurnId, Is.EqualTo(2));
        }

        [TestCase(0)]
        [TestCase(-1)]
        public void LegacyResponseUsesCurrentTurn(int legacyTurn)
        {
            var buffer = new CoopTurnBuffer(4);
            var response = new CoopClient.ResolveData { turnId = legacyTurn };

            Assert.That(buffer.Receive(response), Is.True);
            Assert.That(response.turnId, Is.EqualTo(4));
            Assert.That(buffer.Current, Is.SameAs(response));
        }

        [Test]
        public void NullResponseLeavesPendingResponseIntact()
        {
            var buffer = new CoopTurnBuffer(1);
            var response = new CoopClient.ResolveData { turnId = 1 };
            buffer.Receive(response);

            Assert.That(buffer.Receive(null), Is.False);
            Assert.That(buffer.Current, Is.SameAs(response));
        }

        [Test]
        public void RepeatedCurrentResponseUsesLatestServerValue()
        {
            var buffer = new CoopTurnBuffer(1);
            buffer.Receive(new CoopClient.ResolveData { turnId = 1, monsterHp = 100 });
            var updated = new CoopClient.ResolveData { turnId = 1, monsterHp = 50 };

            Assert.That(buffer.Receive(updated), Is.True);
            Assert.That(buffer.Current, Is.SameAs(updated));
            buffer.Advance();
            Assert.That(buffer.Current, Is.Null);
        }
    }
}
