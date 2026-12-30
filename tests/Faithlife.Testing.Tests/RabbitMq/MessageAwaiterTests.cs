using Faithlife.Testing.RabbitMq;
using NUnit.Framework;

namespace Faithlife.Testing.Tests.RabbitMq
{
	[TestFixture]
	internal sealed class MessageAwaiterTests
	{
		[TestCase("""{ "id": 1, "day": "monday", "names": ["a"], "created": "2020-01-02T03:04:05Z" }""", TestName = "TestReadCamelCase")]
		[TestCase("""{ "ID": 1, "Day": "Monday", "Names": ["a"], "Created": "2020-01-02T03:04:05Z" }""", TestName = "TestReadCaseInsensitive")]
		[TestCase("""{ "id": "1", "day": 1, "names": ["a"], "created": "2020-01-02T03:04:05Z" }""", TestName = "TestReadCoercedValues")]
		[TestCase("""{ "id": 1, "day": "monday", "names": ["a"], "created": "2020-01-02T03:04:05Z", "extra": {} }""", TestName = "TestReadExtraProperty")]
		[TestCase("""{ /* comment */ "id": 1, "day": "monday", "names": ["a",], "created": "2020-01-02T03:04:05Z", }""", TestName = "TestReadCommentsAndTrailingCommas")]
		public void TestReadMessage(string json)
		{
			var awaiter = new MessageAwaiter<MessageDto>(new { }, m => m.Id == 1);

			AssertEx.HasValue(MessageAwaiter<MessageDto>.GetMatches([awaiter], json).SingleOrDefault())
				.HasValue(a => a.Message)
				.IsTrue(m => m.Day == DayOfWeek.Monday)
				.IsTrue(m => m.Names.Single() == "a")
				.IsTrue(m => m.Created == new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc))
				.IsTrue(m => m.Created.Kind == DateTimeKind.Utc);
		}

		[TestCase("00000000-0000-0000-0000-000000000001")]
		[TestCase("00000000000000000000000000000001")]
		public void TestReadGuid(string guid)
		{
			var awaiter = new MessageAwaiter<GuidDto>(new { }, m => m.Value == new Guid("00000000-0000-0000-0000-000000000001"));

			Assert.That(MessageAwaiter<GuidDto>.GetMatches([awaiter], $$"""{ "value": "{{guid}}" }"""), Is.EqualTo(new[] { awaiter }));
		}

		[TestCase("")]
		[TestCase("null")]
		[TestCase("{ id: 1 }")]
		public void TestMalformedMessage(string json)
		{
			var awaiter = new MessageAwaiter<MessageDto>(new { }, m => m.Id == 1);

			Assert.That(MessageAwaiter<MessageDto>.GetMatches([awaiter], json), Is.Empty);
		}

		private sealed class GuidDto
		{
			public Guid Value { get; set; }
		}

		private sealed class MessageDto
		{
			public int Id { get; set; }
			public DayOfWeek Day { get; set; }
			public IReadOnlyList<string> Names { get; set; }
			public DateTime Created { get; set; }
		}
	}
}
