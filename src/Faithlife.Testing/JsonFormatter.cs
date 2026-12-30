using System.Collections;
using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Faithlife.Testing
{
	/// <summary>
	/// Formats values as human-readable JSON for assertion messages.
	/// </summary>
	/// <remarks>Walks the object graph using the <c>System.Text.Json</c> metadata of each value's runtime type,
	/// because <see cref="JsonSerializer"/> only writes the members of the declared type.</remarks>
	internal static class JsonFormatter
	{
		public static string Format(object value) => Format(value, 1);

		private static string Format(object value, int tabLevel)
		{
			if (tabLevel > c_maxDepth)
				throw new JsonException($"A possible object cycle was detected; the object depth is larger than {c_maxDepth}.");

			switch (value)
			{
				case null:
					return "null";

				// On .NET Framework, System.Text.Json writes 0.1 as 0.10000000000000001.
				case double or float:
					return FormatNumber(((IFormattable) value).ToString("R", CultureInfo.InvariantCulture));
				case decimal d:
					return FormatNumber(d.ToString(CultureInfo.InvariantCulture));

				// System.Text.Json fails to write the properties of these types.
				case Exception e:
					return FormatScalar($"[{e.GetType()}: {e.Message}]");
				case CultureInfo c:
					return FormatScalar(c.Name);

				// System.Text.Json doesn't support multidimensional arrays.
				case Array { Rank: > 1 } a:
					return Format(GetNestedItems(a, []), tabLevel);
			}

			if (TryGetOptionalValue(value, out var hasValue, out var optionalValue))
				return Format(hasValue ? optionalValue : null, tabLevel);

			// JValue implements IEnumerable, so it would otherwise be written as an empty array.
			var type = value.GetType();
			if (type.FullName == "Newtonsoft.Json.Linq.JValue")
				return Format(type.GetProperty("Value").GetValue(value), tabLevel);

			var typeInfo = s_options.GetTypeInfo(type);
			return typeInfo.Kind switch
			{
				JsonTypeInfoKind.Object => FormatObject(GetProperties(typeInfo, value), tabLevel),
				JsonTypeInfoKind.Dictionary => FormatObject(GetEntries((IEnumerable) value), tabLevel),
				JsonTypeInfoKind.Enumerable when value is IEnumerable items => FormatContainer(
					"[",
					"]",
					padding: "",
					items.Cast<object>().Select(x => Format(x, tabLevel + 1)).ToList(),
					tabLevel),
				_ => FormatScalar(value),
			};
		}

		private static string FormatScalar(object value)
		{
			try
			{
				return JsonSerializer.Serialize(value, value.GetType(), s_options);
			}
			catch (NotSupportedException) when (value is not string)
			{
				// Don't let one unsupported value (e.g. a delegate or `Type`) hide the rest of the object.
				return FormatScalar(value.ToString() ?? "");
			}
		}

		private static string FormatNumber(string text)
		{
			if (!char.IsDigit(text[text.Length - 1]))
				return $"\"{text}\""; // NaN or Infinity

			return text.Contains('.') || text.Contains('E') ? text : text + ".0";
		}

		private static string FormatObject(IEnumerable<(string Name, object Value)> properties, int tabLevel) =>
			FormatContainer(
				"{",
				"}",
				padding: " ",
				properties.Select(x => $"\"{x.Name}\": {Format(x.Value, tabLevel + 1)}").ToList(),
				tabLevel);

		private static string FormatContainer(string open, string close, string padding, List<string> children, int tabLevel)
		{
			if (children.Count == 0)
				return open + close;

			var shortJson = open + padding + string.Join(", ", children) + padding + close;
			if (shortJson.Length + tabLevel * 4 < c_maxLineLength)
				return shortJson;

			var indent = new string('\t', tabLevel);
			return $"{open}\n{string.Join(",\n", children.Select(x => $"{indent}\t{x}"))}\n{indent}{close}";
		}

		private static IEnumerable<(string Name, object Value)> GetProperties(JsonTypeInfo typeInfo, object obj)
		{
			foreach (var property in typeInfo.Properties)
			{
				if (property.Get is null)
					continue;

				var value = property.Get(obj);
				if (value is null || property.ShouldSerialize?.Invoke(obj, value) == false)
					continue;

				if (TryGetOptionalValue(value, out var hasValue, out _) && !hasValue)
					continue;

				yield return (property.Name, value);
			}
		}

		private static IEnumerable<(string Name, object Value)> GetEntries(IEnumerable dictionary)
		{
			if (dictionary is IDictionary nonGeneric)
			{
				foreach (var key in nonGeneric.Keys)
					yield return (FormatKey(key), nonGeneric[key]);
			}
			else
			{
				foreach (var pair in dictionary)
				{
					// The items are usually `KeyValuePair<TKey, TValue>`, but `JObject` enumerates `JProperty`.
					var pairType = pair.GetType();
					var keyProperty = pairType.GetProperty("Key") ?? pairType.GetProperty("Name");
					yield return (FormatKey(keyProperty.GetValue(pair)), pairType.GetProperty("Value").GetValue(pair));
				}
			}
		}

		private static string FormatKey(object key) =>
			key is DateTime or DateTimeOffset ? FormatScalar(key).Trim('"') : Convert.ToString(key, CultureInfo.InvariantCulture);

		private static IEnumerable<object> GetNestedItems(Array array, int[] indices)
		{
			var dimension = indices.Length;
			for (var index = array.GetLowerBound(dimension); index <= array.GetUpperBound(dimension); index++)
			{
				int[] itemIndices = [.. indices, index];
				yield return itemIndices.Length == array.Rank ? array.GetValue(itemIndices) : GetNestedItems(array, itemIndices);
			}
		}

		// Recognizes `Faithlife.Utility.Optional<T>` (and compatible types) without depending on it. Its `Value` property throws if there is no value.
		private static bool TryGetOptionalValue(object obj, out bool hasValue, out object value)
		{
			hasValue = false;
			value = null;

			var type = obj.GetType();
			if (!type.IsGenericType || type.GetGenericTypeDefinition().Name != "Optional`1")
				return false;

			var valueProperty = type.GetProperty("Value");
			if (valueProperty is null || type.GetProperty("HasValue")?.GetValue(obj) is not bool objHasValue)
				return false;

			hasValue = objHasValue;
			if (hasValue)
				value = valueProperty.GetValue(obj);
			return true;
		}

		private const int c_maxDepth = 64;
		private const int c_maxLineLength = 100;

		private static readonly JsonSerializerOptions s_options = new()
		{
			Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
			Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
			IncludeFields = true,
			PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
			TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
		};
	}
}
