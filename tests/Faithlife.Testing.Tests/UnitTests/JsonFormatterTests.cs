using System.Collections;
using System.Globalization;
using Faithlife.Utility;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Faithlife.Testing.Tests.UnitTests
{
	[TestFixture]
	internal sealed class JsonFormatterTests
	{
		[TestCaseSource(nameof(FormatTestCases))]
		public void TestFormat(object value, string expected)
		{
			Assert.That(JsonFormatter.Format(value), Is.EqualTo(expected));
		}

		[Test]
		public void TestCycle()
		{
			var node = new Node { Name = "a" };
			node.Children = [node, node];

			Assert.Throws<System.Text.Json.JsonException>(() => JsonFormatter.Format(node));
		}

		[Test, ExpectedMessage(@"Expected:
	value == null

Actual:
	value = <Faithlife.Testing.Tests.UnitTests.JsonFormatterTests+ThrowingDto> [System.InvalidOperationException: This is a test.]")]
		public void TestThrowingGetter()
		{
			var value = new ThrowingDto();
			AssertEx.IsTrue(() => value == null);
		}

		private static IEnumerable<TestCaseData> FormatTestCases()
		{
			// Values that are written the same way as by `Faithlife.Json`.
			yield return Create("Null", null, "null");
			yield return Create("NullProperty", new Node { Name = "a" }, """{ "name": "a" }""");
			yield return Create("NullItem", new[] { null, "x" }, """[null, "x"]""");
			yield return Create("NullDictionaryValue", new Dictionary<string, string> { ["Key"] = null }, """{ "Key": null }""");
			yield return Create("Double", new[] { 0.1, 5, 1e300, -1.5 }, "[0.1, 5.0, 1E+300, -1.5]");
			yield return Create("Float", new[] { 0.1f, 5 }, "[0.1, 5.0]");
			yield return Create("Decimal", new[] { 1.10m, 5 }, "[1.10, 5.0]");
			yield return Create("NonFinite", new[] { double.NaN, double.NegativeInfinity }, """["NaN", "-Infinity"]""");
			yield return Create("Text", new[] { "λόγος", "בְּרֵאשִׁית", "<a href='x'>&+", "\"\\\n" }, """["λόγος", "בְּרֵאשִׁית", "<a href='x'>&+", "\"\\\n"]""");
			yield return Create("Enum", new object[] { DayOfWeek.Monday, FileAccess.ReadWrite, FileShare.Read | FileShare.Delete, (DayOfWeek) 99 }, """["monday", "readWrite", "read, delete", 99]""");
			yield return Create("EnumKey", new Dictionary<DayOfWeek, int> { [DayOfWeek.Monday] = 1 }, """{ "Monday": 1 }""");
			yield return Create("DateTimeKey", new Dictionary<DateTime, int> { [new(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc)] = 1 }, """{ "2020-01-02T03:04:05Z": 1 }""");
			yield return Create("NonGenericDictionary", new Hashtable { ["Key"] = 1 }, """{ "Key": 1 }""");
			yield return Create("ReadOnlyDictionary", new ReadOnlyMap(), """{ "Key": 1 }""");
			yield return Create("Dates", new object[] { new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc), new DateTimeOffset(2020, 1, 2, 3, 4, 5, TimeSpan.FromHours(-7)) }, """["2020-01-02T03:04:05Z", "2020-01-02T03:04:05-07:00"]""");
			yield return Create("Scalars", new object[] { Guid.Empty, new Uri("http://example.com/"), new byte[] { 1, 2, 3 }, CultureInfo.GetCultureInfo("en-US") }, """["00000000-0000-0000-0000-000000000000", "http://example.com/", "AQID", "en-US"]""");
			yield return Create("RuntimeType", new Holder { Base = new Derived { Name = "a", Extra = 1 }, Interface = new Derived { Name = "b" }, List = [new Derived { Name = "c" }] }, """
				{
						"base": { "extra": 1, "name": "a" },
						"interface": { "extra": 0, "name": "b" },
						"list": [{ "extra": 0, "name": "c" }]
					}
				""");
			yield return Create("Fields", new[] { (1, "a") }, """[{ "item1": 1, "item2": "a" }]""");
			yield return Create("LazyEnumerable", Enumerable.Range(1, 3).Select(x => x * 2), "[2, 4, 6]");
			yield return Create("MultidimensionalArray", CreateGrid(), "[[1, 2], [3, 4]]");
			yield return Create("JToken", JObject.Parse("""{ "a": [1, "x", null], "B": { "c": true } }"""), """{ "a": [1, "x", null], "B": { "c": true } }""");
			yield return Create("RepeatedReference", RepeatReference(), """{ "name": "a", "children": [{ "name": "b" }, { "name": "b" }] }""");

			// Values that `Faithlife.Json` failed to write or wrote differently.
			yield return Create("FractionalSeconds", new[] { new DateTime(2020, 1, 2, 3, 4, 5, 678, DateTimeKind.Utc) }, """["2020-01-02T03:04:05.678Z"]""");
			yield return Create("UnspecifiedDateTime", new[] { new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Unspecified) }, """["2020-01-02T03:04:05"]""");
			yield return Create("Optional", new OptionalDto { Value = 1, Null = new Optional<string>(null) }, """{ "value": 1, "null": null }""");
			yield return Create("Exception", new[] { new InvalidOperationException("This is a test.") }, """["[System.InvalidOperationException: This is a test.]"]""");
			yield return Create("Unsupported", new { a = 1, b = typeof(string) }, """{ "a": 1, "b": "System.String" }""");

			static TestCaseData Create(string name, object value, string expected) =>
				new TestCaseData(value, expected.ReplaceLineEndings("\n")).SetName($"{nameof(TestFormat)}{name}");

			static Array CreateGrid()
			{
				var grid = Array.CreateInstance(typeof(int), 2, 2);
				grid.SetValue(1, 0, 0);
				grid.SetValue(2, 0, 1);
				grid.SetValue(3, 1, 0);
				grid.SetValue(4, 1, 1);
				return grid;
			}

			static Node RepeatReference()
			{
				var child = new Node { Name = "b" };
				return new Node { Name = "a", Children = [child, child] };
			}
		}

		private sealed class Node
		{
			public string Name { get; set; }
			public IReadOnlyList<Node> Children { get; set; }
		}

		private sealed class ThrowingDto
		{
#pragma warning disable CA1822 // Mark members as static
			public int Value => throw new InvalidOperationException("This is a test.");
#pragma warning restore CA1822 // Mark members as static
		}

		private sealed class OptionalDto
		{
			public Optional<int> Value { get; set; }
			public Optional<int> Missing { get; set; }
			public Optional<string> Null { get; set; }
		}

		private interface IBase
		{
			string Name { get; }
		}

		private class Base : IBase
		{
			public string Name { get; set; }
		}

		private sealed class Derived : Base
		{
			public int Extra { get; set; }
		}

		private sealed class Holder
		{
			public Base Base { get; set; }
			public IBase Interface { get; set; }
			public List<Base> List { get; set; }
		}

		private sealed class ReadOnlyMap : IReadOnlyDictionary<string, int>
		{
			public int Count => 1;
			public IEnumerable<string> Keys => ["Key"];
			public IEnumerable<int> Values => [1];
			public int this[string key] => 1;
			public bool ContainsKey(string key) => key == "Key";
			public bool TryGetValue(string key, out int value)
			{
				value = 1;
				return ContainsKey(key);
			}

			public IEnumerator<KeyValuePair<string, int>> GetEnumerator()
			{
				yield return new("Key", 1);
			}

			IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
		}
	}
}
