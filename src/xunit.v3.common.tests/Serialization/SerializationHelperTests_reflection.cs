using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text;
using Xunit;
using Xunit.Sdk;

#if NETFRAMEWORK
using System.Diagnostics;
using System.Xml;
#endif

#pragma warning disable CA1052 // This is used as an instance in one of the tests
public class SerializationHelperTests
#pragma warning restore CA1052
{
	static readonly Lazy<string> LocalOffset = new(() =>
	{
		var now = new DateTime(2022, 4, 21, 23, 18, 19, 20, DateTimeKind.Local);
		var offset = now - now.ToUniversalTime();
		return $"{(offset.Hours >= 0 ? "+" : "")}{offset.Hours:00}:{offset.Minutes:00}";
	});

	public static TheoryData<object?, string> NonNullSuccessData = new()
	{
		// Supported built-in types just contain a type index and the value
		{ "String value", $"0:{ToBase64("String value")}" },
		{ 'a', "1:97" },
		{ (byte)1, "2:1" },
		{ (sbyte)2, "3:2" },
		{ (short)3, "4:3" },
		{ (ushort)4, "5:4" },
		{ 5, "6:5" },
		{ 6U, "7:6" },
		{ 7L, "8:7" },
		{ 8UL, "9:8" },
		// Floats and doubles are converted to byte[] and then serialized
		{ 21.12f, $"10:{ToBase64("t:-4:System.Byte\nr:6:1\ntl:6:4\nl0:6:4\nlb0:6:0\ni0:2:195\ni1:2:245\ni2:2:168\ni3:2:65")}" },
		{ 21.12d, $"11:{ToBase64("t:-4:System.Byte\nr:6:1\ntl:6:8\nl0:6:8\nlb0:6:0\ni0:2:31\ni1:2:133\ni2:2:235\ni3:2:81\ni4:2:184\ni5:2:30\ni6:2:53\ni7:2:64")}" },
		{ 21.12m, "12:21.12" },
		{ true, "13:True" },
		{ new DateTime(2022, 4, 21, 23, 18, 19, 20, DateTimeKind.Utc), "14:2022-04-21T23:18:19.0200000Z" },
		{ new DateTime(2022, 4, 21, 23, 18, 19, 20, DateTimeKind.Local), "14:2022-04-21T23:18:19.0200000" + LocalOffset.Value },
		{ new DateTime(2022, 4, 21, 23, 18, 19, 20, DateTimeKind.Unspecified), "14:2022-04-21T23:18:19.0200000" },
		{ new DateTimeOffset(2022, 4, 21, 23, 19, 20, 21, TimeSpan.Zero), "15:2022-04-21T23:19:20.0210000+00:00" },
		{ new DateTimeOffset(2022, 4, 21, 23, 19, 20, 21, TimeSpan.FromHours(5)), "15:2022-04-21T23:19:20.0210000+05:00" },
		{ new DateTimeOffset(2022, 4, 21, 23, 19, 20, 21, TimeSpan.FromHours(-5.5)), "15:2022-04-21T23:19:20.0210000-05:30" },
		{ new TimeSpan(1, 2, 3, 4, 5), "16:1.02:03:04.0050000" },
		{ BigInteger.Parse("123456789009876543210123456789"), "17:123456789009876543210123456789" },
#if NET8_0_OR_GREATER
		{ new DateOnly(2023, 1, 7), "18:738526" },
		{ new TimeOnly(9, 4, 15), "19:326550000000" },
#endif
		{ new Version(1, 2, 3, 4), "20:1.2.3.4" },
#if NET8_0_OR_GREATER
		{ new Index(42, fromEnd: true), "21:^42" },
		{ new Range(10, new Index(10, fromEnd: true)), "22:10..^10" },
#endif
		{ new Guid("cbe55b7a-51ad-4e97-a3d9-e41e1db75364"), "23:cbe55b7a51ad4e97a3d9e41e1db75364" },
		{ new Uri("https://xunit.net/"), $"24:{ToBase64("https://xunit.net/")}" },  // Absolute
		{ new Uri("a/b#c", UriKind.Relative), $"24:{ToBase64("a/b#c")}" },          // Relative

		// Types are serialized as their type name
		{ typeof(string), "-4:System.String" },

		// IXunitSerializable
		{ new MySerializable(1, "2", 3.4m), $"-3:{ToBase64(SerializationHelper.TypeToSerializedTypeName(typeof(MySerializable)))}:{ToBase64($"p1:6:1\np2:0:{ToBase64("2")}\np3:12:3.4")}" },

		// IXunitSerializer (takes precedence over IXunitSerializable)
		{ new MyCustomType { Age = 42, Name = "Someone" }, $"-3:{ToBase64(SerializationHelper.TypeToSerializedTypeName(typeof(MyCustomType)))}:{ToBase64("42:Someone")}" },

		// Enums
		{ MyEnum.MyValue, $"-3:{ToBase64(SerializationHelper.TypeToSerializedTypeName(typeof(MyEnum)))}:{ToBase64("123")}" },
		{ (MyEnum)int.MinValue, $"-3:{ToBase64(SerializationHelper.TypeToSerializedTypeName(typeof(MyEnum)))}:{ToBase64("-2147483648")}" },
		{ (MyEnum)int.MaxValue, $"-3:{ToBase64(SerializationHelper.TypeToSerializedTypeName(typeof(MyEnum)))}:{ToBase64("2147483647")}" },
		{ (MyUnsignedEnum)ulong.MinValue, $"-3:{ToBase64(SerializationHelper.TypeToSerializedTypeName(typeof(MyUnsignedEnum)))}:{ToBase64("0")}" },
		{ (MyUnsignedEnum)ulong.MaxValue, $"-3:{ToBase64(SerializationHelper.TypeToSerializedTypeName(typeof(MyUnsignedEnum)))}:{ToBase64("18446744073709551615")}" },
#if NETFRAMEWORK
		{ PerformanceCounterType.AverageCount64, $"-3:{ToBase64(SerializationHelper.TypeToSerializedTypeName(typeof(PerformanceCounterType)))}:{ToBase64(((int)PerformanceCounterType.AverageCount64).ToString())}" },
#endif

		// Tuples (tuples > 8 items in length are chained, https://github.com/xunit/xunit/issues/3401)
		{ (Greeting: "Hello world", Value: 42), $"-3:{ToBase64(SerializationHelper.TypeToSerializedTypeName(typeof((string Greeting, int Value))))}:{ToBase64($"0:{ToBase64("Hello world")}\n6:42")}" },
		{ Tuple.Create(default(string), 2112), $"-3:{ToBase64(SerializationHelper.TypeToSerializedTypeName(typeof(Tuple<string, int>)))}:{ToBase64($"-1\n6:2112")}" },
		{ ValueTuple.Create(default(object), 2600), $"-3:{ToBase64(SerializationHelper.TypeToSerializedTypeName(typeof(ValueTuple<object, int>)))}:{ToBase64($"-1\n6:2600")}" },
		{ (15, 16, 17), $"-3:{
			ToBase64(SerializationHelper.TypeToSerializedTypeName(typeof((int, int, int))))}:{ToBase64("6:15\n6:16\n6:17")
		}" },
		{ (8, 9, 10, 11, 12, 13, 14, 15, 16, 17), $"-3:{
			ToBase64(SerializationHelper.TypeToSerializedTypeName(typeof((int, int, int, int, int, int, int, int, int, int))))}:{ToBase64($"6:8\n6:9\n6:10\n6:11\n6:12\n6:13\n6:14\n-3:{
				ToBase64(SerializationHelper.TypeToSerializedTypeName(typeof((int, int, int))))}:{ToBase64("6:15\n6:16\n6:17")
			}")
		}" },
		{ (1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17), $"-3:{
			ToBase64(SerializationHelper.TypeToSerializedTypeName(typeof((int, int, int, int, int, int, int, int, int, int, int, int, int, int, int, int, int))))}:{ToBase64($"6:1\n6:2\n6:3\n6:4\n6:5\n6:6\n6:7\n-3:{
				ToBase64(SerializationHelper.TypeToSerializedTypeName(typeof((int, int, int, int, int, int, int, int, int, int))))}:{ToBase64($"6:8\n6:9\n6:10\n6:11\n6:12\n6:13\n6:14\n-3:{
					ToBase64(SerializationHelper.TypeToSerializedTypeName(typeof((int, int, int))))}:{ToBase64("6:15\n6:16\n6:17")
				}")
			}")
		}" },

		// Types which implement both IFormattable and IParsable<T>
#if NET8_0_OR_GREATER
		{ new FormattableAndParsableStringWrapper("Hello world"), $"-3:{ToBase64(SerializationHelper.TypeToSerializedTypeName(typeof(FormattableAndParsableStringWrapper)))}:{ToBase64("Hello world")}" },
		{ new FormattableAndParsableViaWrapperInterface("Hello world"), $"-3:{ToBase64(SerializationHelper.TypeToSerializedTypeName(typeof(FormattableAndParsableViaWrapperInterface)))}:{ToBase64("Hello world")}" },
#endif

		// Standard union
		{ new MixedSerializableUnion(), $"-3:{ToBase64(SerializationHelper.TypeToSerializedTypeName(typeof(MixedSerializableUnion)))}:{ToBase64("-1")}" },
		{ new MixedSerializableUnion("Hello"), $"-3:{ToBase64(SerializationHelper.TypeToSerializedTypeName(typeof(MixedSerializableUnion)))}:{ToBase64($"0:{ToBase64("Hello")}")}" },
		{ new MixedSerializableUnion(42), $"-3:{ToBase64(SerializationHelper.TypeToSerializedTypeName(typeof(MixedSerializableUnion)))}:{ToBase64("6:42")}" },

		// Custom union
		{ new IntOrBoolUnion(42), $"-3:{ToBase64(SerializationHelper.TypeToSerializedTypeName(typeof(IntOrBoolUnion)))}:{ToBase64("6:42")}" },
		{ new IntOrBoolUnion(true), $"-3:{ToBase64(SerializationHelper.TypeToSerializedTypeName(typeof(IntOrBoolUnion)))}:{ToBase64("13:True")}" },
		{ new IntOrBoolUnion(default(int?)), $"-3:{ToBase64(SerializationHelper.TypeToSerializedTypeName(typeof(IntOrBoolUnion)))}:{ToBase64("-1")}" },
		{ new IntOrBoolUnion(default(bool?)), $"-3:{ToBase64(SerializationHelper.TypeToSerializedTypeName(typeof(IntOrBoolUnion)))}:{ToBase64("-1")}" },
		{ new ClassUnion(42), $"-3:{ToBase64(SerializationHelper.TypeToSerializedTypeName(typeof(ClassUnion)))}:{ToBase64("6:42")}" },

		// Trait dictionaries are serialized as a keys list and values arrays
		{
			new Dictionary<string, HashSet<string>>
			{
				{ "foo", new() { "bar", string.Empty } },
				{ "biff", new() { "hello" } }
			},
			$"-2:" +
			ToBase64(
				$"{ToBase64($"{ToBase64("foo")}\n{ToBase64("biff")}")}\n" +
				$"{ToBase64($"{ToBase64("bar")}\n")}\n" +
				$"{ToBase64($"{ToBase64("hello")}")}"
			)
		},

		// Arrays use array notation for embedded types, plus this serialization format:
		//   t = array type, r = ranks, tl = total length, l[n] = length of rank n, lb[n] = lower bound of rank n, i[n] = item[n]
		{ new[] { 1, 2, 3 }, $"[]:{ToBase64("t:-4:System.Int32\nr:6:1\ntl:6:3\nl0:6:3\nlb0:6:0\ni0:6:1\ni1:6:2\ni2:6:3")}" },
		{ new int?[] { 1, null, 3 }, $"[]:{ToBase64("t:-4:System.Nullable`1[[System.Int32]]\nr:6:1\ntl:6:3\nl0:6:3\nlb0:6:0\ni0:6:1\ni1:6\ni2:6:3")}" },
		{ new[] { MyEnum.MyValue }, $"[]:{ToBase64($"t:-4:{SerializationHelper.TypeToSerializedTypeName(typeof(MyEnum))}\nr:6:1\ntl:6:1\nl0:6:1\nlb0:6:0\ni0:-3:{ToBase64(SerializationHelper.TypeToSerializedTypeName(typeof(MyEnum)))}:{ToBase64("123")}")}" },
		{ new[] { new MyCustomType { Age = 42, Name = "Someone" } }, $"[]:{ToBase64($"t:-4:{SerializationHelper.TypeToSerializedTypeName(typeof(MyCustomType))}\nr:6:1\ntl:6:1\nl0:6:1\nlb0:6:0\ni0:-3:{ToBase64(SerializationHelper.TypeToSerializedTypeName(typeof(MyCustomType)))}:{ToBase64("42:Someone")}")}" },

		// Object arrays are allowed to hold any serializable data
		{ new object?[] { 1, "2", 3.4m, null, new MixedSerializableUnion(42) }, $"[]:{ToBase64($"t:-4:System.Object\nr:6:1\ntl:6:5\nl0:6:5\nlb0:6:0\ni0:6:1\ni1:0:{ToBase64("2")}\ni2:12:3.4\ni3:-1\ni4:-3:{ToBase64(SerializationHelper.TypeToSerializedTypeName(typeof(MixedSerializableUnion)))}:{ToBase64("6:42")}")}" },
	};

	public static TheoryData<Type, string> NullSuccessData = new()
	{
		{ typeof(Type), "-4" },
		{ typeof(MyCustomType), "-3" },
		{ typeof((string Greeting, int Value)?), "-3" },
		{ typeof(Tuple<string, int>), "-3" },
		{ typeof(ValueTuple<string, int>?), "-3" },
		{ typeof(MySerializable), "-3" },
		{ typeof(MyEnum?), "-3" },
		{ typeof(MixedSerializableUnion?), "-3" },
		{ typeof(Dictionary<string, HashSet<string>>), "-2" },
		{ typeof(object), "-1" },
		{ typeof(string), "0" },
		{ typeof(char?), "1" },
		{ typeof(byte?), "2" },
		{ typeof(sbyte?), "3" },
		{ typeof(short?), "4" },
		{ typeof(ushort?), "5" },
		{ typeof(int?), "6" },
		{ typeof(uint?), "7" },
		{ typeof(long?), "8" },
		{ typeof(ulong?), "9" },
		{ typeof(float?), "10" },
		{ typeof(double?), "11" },
		{ typeof(decimal?), "12" },
		{ typeof(bool?), "13" },
		{ typeof(DateTime?), "14" },
		{ typeof(DateTimeOffset?), "15" },
		{ typeof(TimeSpan?), "16" },
		{ typeof(BigInteger?), "17" },
#if NET8_0_OR_GREATER
		{ typeof(DateOnly?), "18" },
		{ typeof(TimeOnly?), "19" },
#endif
		{ typeof(Version), "20" },
#if NET8_0_OR_GREATER
		{ typeof(Index?), "21" },
		{ typeof(Range?), "22" },
#endif
		{ typeof(Guid?), "23" },
		{ typeof(Uri), "24" },
	};

	public static class Deserialize
	{
		[Fact]
		public static void GuardClauseForNullSerializedValue()
		{
			var ex = Record.Exception(() => TestableSerializationHelper.Instance.Deserialize(null!));

			var argnEx = Assert.IsType<ArgumentNullException>(ex);
			Assert.Equal("serializedValue", argnEx.ParamName);
		}

		[Theory]
		[InlineData("abc")]
		[InlineData("abc:123")]
		public static void GuardClauseForUnknownTypeIndex(string value)
		{
			var ex = Record.Exception(() => TestableSerializationHelper.Instance.Deserialize(value));

			var argEx = Assert.IsType<ArgumentException>(ex);
			Assert.Equal("serializedValue", argEx.ParamName);
			Assert.StartsWith("Tried to deserialize unknown type index 'abc'", argEx.Message);
		}

		[CulturedTheory(["en-US", "fo-FO"])]
		[MemberData(nameof(NullSuccessData), MemberType = typeof(SerializationHelperTests), DisableDiscoveryEnumeration = true)]
		public static void NullSuccessCases(
			Type _,
			string serialization)
		{
			var result = TestableSerializationHelper.Instance.Deserialize(serialization);

			Assert.Null(result);
		}

		[Fact]
		public static void ArraysCanBeNull()
		{
			var result = TestableSerializationHelper.Instance.Deserialize("[]");

			Assert.Null(result);
		}

		[CulturedTheory(["en-US", "fo-FO"], DisableDiscoveryEnumeration = true)]
		[MemberData(nameof(NonNullSuccessData), MemberType = typeof(SerializationHelperTests))]
		public static void NonNullSuccessCases<T>(
			T? expectedValue,
			string serialization)
		{
			var result = TestableSerializationHelper.Instance.Deserialize<T>(serialization);

			Assert.Equivalent(expectedValue, result);
		}

#if NETFRAMEWORK

		[Theory]
		[InlineData("18:738526", "DateOnly")]
		[InlineData("18", "DateOnly")]
		[InlineData("19:326550000000", "TimeOnly")]
		[InlineData("19", "TimeOnly")]
		[InlineData("21:123", "Index")]
		[InlineData("21", "Index")]
		[InlineData("22:1..2", "Range")]
		[InlineData("22", "Range")]
		public static void UnsupportedPlatform(
			string value,
			string typeName)
		{
			var ex = Record.Exception(() => TestableSerializationHelper.Instance.Deserialize(value));

			var argEx = Assert.IsType<ArgumentException>(ex);
			Assert.Equal("serializedValue", argEx.ParamName);
			Assert.StartsWith($"Cannot deserialize value of '{typeName}': unsupported platform", argEx.Message);
		}

#endif

#if NET8_0_OR_GREATER

		[Fact]
		public static void TryParseReturningFalseFails()
		{
			var value = new FormattableClassReturningFalse();
			var serialized = TestableSerializationHelper.Instance.Serialize(value);

			var ex = Record.Exception(() => TestableSerializationHelper.Instance.Deserialize(serialized));

			Assert.NotNull(ex);
			Assert.IsType<InvalidOperationException>(ex);
			Assert.Equal($"Call to IParsable<{typeof(FormattableClassReturningFalse).FullName}>.TryParse(\"Hello world\") returned false", ex.Message);
		}

		class FormattableClassReturningFalse : IFormattable, IParsable<FormattableClassReturningFalse>
		{
			public static FormattableClassReturningFalse Parse(
				string s,
				IFormatProvider? provider) =>
					throw new NotImplementedException();

			public static bool TryParse(
				[NotNullWhen(true)] string? s,
				IFormatProvider? provider,
				[MaybeNullWhen(false)] out FormattableClassReturningFalse result)
			{
				result = null;
				return false;
			}

			public string ToString(
				string? format,
				IFormatProvider? formatProvider) =>
					"Hello world";
		}

		[Fact]
		public static void TryParseReturningNullValueFails()
		{
			var value = new FormattableClassReturningNullValue();
			var serialized = TestableSerializationHelper.Instance.Serialize(value);

			var ex = Record.Exception(() => TestableSerializationHelper.Instance.Deserialize(serialized));

			Assert.NotNull(ex);
			Assert.IsType<InvalidOperationException>(ex);
			Assert.Equal($"Call to IParsable<{typeof(FormattableClassReturningNullValue).FullName}>.TryParse(\"Hello world\") returned a null value", ex.Message);
		}

		class FormattableClassReturningNullValue : IFormattable, IParsable<FormattableClassReturningNullValue>
		{
			public static FormattableClassReturningNullValue Parse(
				string s,
				IFormatProvider? provider) =>
					throw new NotImplementedException();

			public static bool TryParse(
				[NotNullWhen(true)] string? s,
				IFormatProvider? provider,
				[MaybeNullWhen(false)] out FormattableClassReturningNullValue result)
			{
				result = null!;
				return true;
			}

			public string ToString(
				string? format,
				IFormatProvider? formatProvider) =>
					"Hello world";
		}

		[Fact]
		public static void ParseReturningNullValueFails()
		{
			var value = new FormattableClassWithHiddenTryParseReturningNullValue();
			var serialized = TestableSerializationHelper.Instance.Serialize(value);

			var ex = Record.Exception(() => TestableSerializationHelper.Instance.Deserialize(serialized));

			Assert.NotNull(ex);
			Assert.IsType<InvalidOperationException>(ex);
			Assert.Equal($"Call to IParsable<{typeof(FormattableClassWithHiddenTryParseReturningNullValue).FullName}>.Parse(\"Hello world\") returned null", ex.Message);
		}

		interface IParsableWithHiddenTryParse<T> : IParsable<T>
			where T : IParsable<T>
		{
			static bool IParsable<T>.TryParse(
				[NotNullWhen(true)] string? s,
				IFormatProvider? provider,
				[MaybeNullWhen(false)] out T result) =>
					throw new NotImplementedException();
		}

		class FormattableClassWithHiddenTryParseReturningNullValue : IFormattable, IParsableWithHiddenTryParse<FormattableClassWithHiddenTryParseReturningNullValue>
		{
			public static FormattableClassWithHiddenTryParseReturningNullValue Parse(
				string s,
				IFormatProvider? provider) =>
					null!;

			public string ToString(
				string? format,
				IFormatProvider? formatProvider) =>
					"Hello world";
		}

		// Since we invoke this via reflection, hiding the implementation entirely will fail
		[Fact]
		public static void HidingBothParseAndTryParseFails()
		{
			var value = new FormattableClassWithEverythingHidden();
			var serialized = TestableSerializationHelper.Instance.Serialize(value);

			var ex = Record.Exception(() => TestableSerializationHelper.Instance.Deserialize(serialized));

			Assert.NotNull(ex);
			Assert.IsType<InvalidOperationException>(ex);
			Assert.Equal($"Could not find Parse or TryParse method for IParsable<{typeof(FormattableClassWithEverythingHidden).FullName}>", ex.Message);
		}

		interface IParsableWithEverythingHidden<T> : IParsable<T>
			where T : IParsable<T>
		{
			static T IParsable<T>.Parse(
				string s,
				IFormatProvider? provider) =>
					throw new NotImplementedException();

			static bool IParsable<T>.TryParse(
				[NotNullWhen(true)] string? s,
				IFormatProvider? provider,
				[MaybeNullWhen(false)] out T result) =>
					throw new NotImplementedException();
		}

		class FormattableClassWithEverythingHidden : IFormattable, IParsableWithEverythingHidden<FormattableClassWithEverythingHidden>
		{
			public string ToString(
				string? format,
				IFormatProvider? formatProvider) =>
					"Hello world";
		}

#endif  // NET8_0_OR_GREATER

		[Fact]
		public static void NullUnionValue_WithoutConstructor()
		{
			var union = ClassUnion.Empty();
			var serialized = TestableSerializationHelper.Instance.Serialize(union);

			var ex = Record.Exception(() => TestableSerializationHelper.Instance.Deserialize(serialized));

			Assert.NotNull(ex);
			Assert.IsType<ArgumentException>(ex);
			Assert.StartsWith("Union type 'SerializationHelperTests+ClassUnion' must have a public parameterless constructor to deserialize a null union value", ex.Message);
		}

		[Fact]
		public static void NonNullUnionValue_WithoutConstructor()
		{
			var union = ClassUnion.Empty();
			union.Value = "Hello";
			var serialized = TestableSerializationHelper.Instance.Serialize(union);

			var ex = Record.Exception(() => TestableSerializationHelper.Instance.Deserialize(serialized));

			Assert.NotNull(ex);
			Assert.IsType<ArgumentException>(ex);
			Assert.StartsWith("Union type 'SerializationHelperTests+ClassUnion' must have a public single-parameter constructor which accepts union value type 'string'", ex.Message);
		}
	}

	public static class IsSerializable
	{
		public static TheoryData<Type> SupportedTypes =
		[
			typeof(Type),
			typeof(IXunitSerializable),
			typeof(Dictionary<string, HashSet<string>>),
			typeof(object),
			typeof(string),
			typeof(char),
			typeof(byte),
			typeof(sbyte),
			typeof(short),
			typeof(ushort),
			typeof(int),
			typeof(uint),
			typeof(long),
			typeof(ulong),
			typeof(float),
			typeof(double),
			typeof(decimal),
			typeof(bool),
			typeof(DateTime),
			typeof(DateTimeOffset),
			typeof(TimeSpan),
			typeof(BigInteger),
#if NET8_0_OR_GREATER
			typeof(DateOnly),
			typeof(TimeOnly),
#endif
			typeof(Version),
#if NET8_0_OR_GREATER
			typeof(Index),
			typeof(Range),
#endif
			typeof(Guid),
			typeof(Uri),
			// Registered into TestableSerializationHelper by default
#if NETFRAMEWORK
			typeof(PerformanceCounterType),
#endif
			typeof(MyEnum),
			typeof((string, int)),
			typeof(Tuple<string, int>),
			typeof(ValueTuple<string, int>),
			typeof(MyCustomType),
			typeof(MixedSerializableUnion),
		];

		[CulturedTheory(["en-US", "fo-FO"])]
		[MemberData(nameof(SupportedTypes), DisableDiscoveryEnumeration = true)]
		public static void SuccessCases(Type type)
		{
			Assert.True(TestableSerializationHelper.Instance.IsSerializable(null, type));

			if (type.IsValueType)
			{
				var nullableType = typeof(Nullable<>).MakeGenericType(type);

				Assert.True(TestableSerializationHelper.Instance.IsSerializable(null, nullableType));
			}
		}

		[Fact]
		public static void CanSerializeRuntimeType()
		{
			// Type is abstract; RuntimeType is what you get at runtime and since it's
			// internal, we can't just call typeof() to get one
			var type = 42.GetType().GetType();

			Assert.True(TestableSerializationHelper.Instance.IsSerializable(null, type));
		}

		[Fact]
		public static void CannotSerializeGenericArgumentType()
		{
			var value = typeof(ClassWithGenericMethod).GetMethod(nameof(ClassWithGenericMethod.GenericMethod))!.GetGenericArguments()[0];
			var type = value.GetType();

			Assert.False(TestableSerializationHelper.Instance.IsSerializable(value, type));
		}

		class ClassWithGenericMethod
		{
#pragma warning disable CA1822 // Mark members as static
			public void GenericMethod<U>() { }
#pragma warning restore CA1822 // Mark members as static
		}

		[Fact]
		public static void CannotSerializeGenericArgumentTypeInsideArray()
		{
			Type[] value =
			[
				// Okay
				typeof(Type),
				// Not okay
				typeof(ClassWithGenericMethod).GetMethod(nameof(ClassWithGenericMethod.GenericMethod))!.GetGenericArguments()[0],
			];
			var type = value.GetType();

			Assert.False(TestableSerializationHelper.Instance.IsSerializable(value, type));
		}

		[Fact]
		public static void NonUnionType()
		{
			var serializer = TestableSerializationHelper.Instance.FindXunitSerializer(typeof(MixedSerializableUnion));
			Assert.NotNull(serializer);

			var result = serializer.IsSerializable(typeof(string), null, out var failureReason);
			Assert.False(result);
			Assert.Equal("Type 'string' does not implement union interface 'System.Runtime.CompilerServices.IUnion'", failureReason);
		}

		[Fact]
		public static void NonSerializableUnionValue()
		{
			var union = new MixedSerializableUnion(new Unserializable());
			var serializer = TestableSerializationHelper.Instance.FindXunitSerializer(typeof(MixedSerializableUnion));
			Assert.NotNull(serializer);

			var result = serializer.IsSerializable(typeof(MixedSerializableUnion), union, out var failureReason);

			Assert.False(result);
			Assert.Equal("Union type 'SerializationHelperTests+MixedSerializableUnion' contains value type 'SerializationHelperTests+Unserializable' which is not serializable", failureReason);
		}
	}

	public static class Serialize
	{
		[CulturedTheory(["en-US", "fo-FO"])]
		[MemberData(nameof(NullSuccessData), MemberType = typeof(SerializationHelperTests), DisableDiscoveryEnumeration = true)]
		public static void NullSuccessCases(
			Type nullableType,
			string? expectedSerialization)
		{
			var result = TestableSerializationHelper.Instance.Serialize(null, nullableType);

			Assert.Equal(expectedSerialization, result);
		}

		[Theory]
		[InlineData(typeof(object[]))]
		[InlineData(typeof(int?[]))]
		public static void ArraysCanBeNull(Type arrayType)
		{
			var result = TestableSerializationHelper.Instance.Serialize(null, arrayType);

			Assert.Equal("[]", result);
		}

		[CulturedTheory(["en-US", "fo-FO"], DisableDiscoveryEnumeration = true)]
		[MemberData(nameof(NonNullSuccessData), MemberType = typeof(SerializationHelperTests))]
		public static void NonNullSuccessCases<T>(
			T? value,
			string? expectedSerialization)
		{
			var result = TestableSerializationHelper.Instance.Serialize(value);

			Assert.Equal(expectedSerialization, result);
		}

#pragma warning disable xUnit1047

		public static IEnumerable<TheoryDataRow<object?, Type, string>> FailureData()
		{
#if NETFRAMEWORK
			yield return new(ConformanceLevel.Auto, typeof(ConformanceLevel), "Cannot serialize enum of type 'System.Xml.ConformanceLevel' because it lives in the GAC");
#endif

			// Unsupported built-in types can't be serialized
			yield return new(new Exception(), typeof(Exception), "Cannot serialize a value of type 'System.Exception': unsupported type for serialization");

			// Custom types which aren't IXunitSerializable can't be serialized
			yield return new(new SerializationHelperTests(), typeof(SerializationHelperTests), "Cannot serialize a value of type 'SerializationHelperTests': unsupported type for serialization");

			// If IXunitSerializable return false, the value can't be serialized
			yield return new(new Unserializable(), typeof(Unserializable), "I always fail");

			// Non-null value, incompatible type
			yield return new(new object(), typeof(MyEnum), "Cannot serialize a value of type 'System.Object' as type 'SerializationHelperTests+MyEnum' because it's type-incompatible");

			// Null value, non-nullable type
			yield return new(null, typeof(int), "Cannot serialize a null value as type 'System.Int32' because it's type-incompatible");

			// Object is a special case: can only be serialized as null
			yield return new(new object(), typeof(object), "Cannot serialize a non-null value of type 'System.Object'");

			// Cannot serialize generic argument types
			yield return new(typeof(ClassWithGenericMethod).GetMethod(nameof(ClassWithGenericMethod.GenericMethod))!.GetGenericArguments()[0], typeof(Type), "Cannot serialize typeof(U) because it has no full name");

			// Values in tuples must be serializable
			yield return new(Tuple.Create(new object()), typeof(Tuple<object>), "Exception serializing tuple value of type 'Tuple<object>': Cannot serialize a non-null value of type 'System.Object'");
			yield return new(ValueTuple.Create(new Exception()), typeof(ValueTuple<Exception>), "Exception serializing tuple value of type 'ValueTuple<Exception>': Cannot serialize a value of type 'System.Exception': unsupported type for serialization");

			// Values in union must be serializable
			yield return new(new MixedSerializableUnion(new Unserializable()), typeof(MixedSerializableUnion), "Union type 'SerializationHelperTests+MixedSerializableUnion' contains value type 'SerializationHelperTests+Unserializable' which is not serializable");
		}

#pragma warning restore xUnit1047

		class ClassWithGenericMethod
		{
#pragma warning disable CA1822 // Mark members as static
			public void GenericMethod<U>() { }
#pragma warning restore CA1822 // Mark members as static
		}

		[CulturedTheory(["en-US", "fo-FO"], DisableDiscoveryEnumeration = true)]
		[MemberData(nameof(FailureData))]
		public static void FailureCases(
			object? value,
			Type valueType,
			string expectedExceptionMessage)
		{
			var ex = Record.Exception(() => TestableSerializationHelper.Instance.Serialize(value, valueType));

			Assert.NotNull(ex);
			var argEx = Assert.IsType<ArgumentException>(ex);
			Assert.Equal("value", argEx.ParamName);
			Assert.StartsWith(expectedExceptionMessage, ex.Message);
		}

#if NET8_0_OR_GREATER

		[Fact]
		public static void FormattableWithoutParsableFails()
		{
			var value = new FormattableClass();

			var ex = Record.Exception(() => TestableSerializationHelper.Instance.Serialize(value));

			Assert.NotNull(ex);
			var argEx = Assert.IsType<ArgumentException>(ex);
			Assert.Equal("value", argEx.ParamName);
			Assert.StartsWith($"Type '{typeof(FormattableClass).FullName}' must implement both IFormattable and IParsable<> to be serialized", ex.Message);
		}

		class FormattableClass : IFormattable
		{
			public string ToString(string? format, IFormatProvider? formatProvider) =>
				throw new NotImplementedException();
		}

#endif  // NET8_0_OR_GREATER
	}

	public static class SerializerRegistration
	{
		[Fact]
		public static void ExceptionThrownBySerializerConstruction()
		{
			var attr = Mocks.RegisterXunitSerializerAttribute(typeof(ThrowingCtor), typeof(object));

			var helper = new TestableSerializationHelper(attr);

			var warning = Assert.Single(helper.Warnings);
			Assert.StartsWith($"Exception while creating serializer type '{typeof(ThrowingCtor).SafeName()}': {typeof(DivideByZeroException).SafeName()}", warning);
		}

		[Fact]
		public static void SerializerDoesNotImplementInterface()
		{
			var attr = Mocks.RegisterXunitSerializerAttribute(typeof(Unserializable), typeof(object));

			var helper = new TestableSerializationHelper(attr);

			var warning = Assert.Single(helper.Warnings);
			Assert.Equal($"Serializer type '{typeof(Unserializable).SafeName()}' does not implement '{typeof(IXunitSerializer).SafeName()}'", warning);
		}

		[Fact]
		public static void NoSupportedTypes()
		{
			var attr = Mocks.RegisterXunitSerializerAttribute(typeof(MyCustomTypeSerializer));

			var helper = new TestableSerializationHelper(attr);

			var warning = Assert.Single(helper.Warnings);
			Assert.Equal($"Serializer type '{typeof(MyCustomTypeSerializer).SafeName()}' does not have any supported types in the registration", warning);
		}

		[Fact]
		public static void CannotRegisterForBuiltInSupportedType()
		{
			var attr = Mocks.RegisterXunitSerializerAttribute(typeof(MyCustomTypeSerializer), typeof(object));

			var helper = new TestableSerializationHelper(attr);

			var warning = Assert.Single(helper.Warnings);
			Assert.Equal($"Serializer type '{typeof(MyCustomTypeSerializer).SafeName()}' tried to register for type '{typeof(object).SafeName()}' which is supported by a built-in serializer", warning);
		}

		[Fact]
		public static void CannotRegisterForTypeThatsAlreadyRegistered()
		{
			var attr1 = Mocks.RegisterXunitSerializerAttribute(typeof(MyCustomTypeSerializer), typeof(MyCustomType));
			var attr2 = Mocks.RegisterXunitSerializerAttribute(typeof(MyUnserializableSerializer), typeof(MyCustomType));

			var helper = new TestableSerializationHelper(attr1, attr2);

			var warning = Assert.Single(helper.Warnings);
			Assert.Equal($"Serializer type '{typeof(MyUnserializableSerializer).SafeName()}' tried to register for type '{typeof(MyCustomType).SafeName()}' which is already supported by serializer type '{typeof(MyCustomTypeSerializer).SafeName()}'", warning);
		}

		[Fact]
		public static void CannotRegisterForArray()
		{
			var attr = Mocks.RegisterXunitSerializerAttribute(typeof(MyCustomTypeSerializer), typeof(MyCustomType[]));

			var helper = new TestableSerializationHelper(attr);

			var warning = Assert.Single(helper.Warnings);
			Assert.Equal($"Serializer type '{typeof(MyCustomTypeSerializer).SafeName()}' tried to register for an array type ('{typeof(MyCustomType[]).SafeName()}'); arrays for supported types are automatically supported (register for the base type instead)", warning);
		}

		[Fact]
		public static void CustomSerializerChosenBeforeBuiltInSerializer()
		{
			var attr = Mocks.RegisterXunitSerializerAttribute(typeof(MyCustomTypeSerializer), typeof(IMyCustomType));
			var helper = new TestableSerializationHelper(attr);

			var serializer = helper.FindXunitSerializer(typeof(MyCustomType));

			Assert.IsType<MyCustomTypeSerializer>(serializer);
		}
	}

	public static class TypeNameSerialization
	{
		public static TheoryData<Type, string> TypeSerializationData = new()
		{
			// Types in mscorlib show up as simple names
			{ typeof(object), "System.Object" },
			// Types outside of mscorlib include their assembly name
			{ typeof(FactAttribute), "Xunit.FactAttribute,xunit.v3.core" },
			// Array types
			{ typeof(FactAttribute[]), "Xunit.FactAttribute[],xunit.v3.core" },
			// Array of arrays with multi-dimensions
			{ typeof(FactAttribute[][,]), "Xunit.FactAttribute[,][],xunit.v3.core" },
			// Open generic type
			{ typeof(IEnumerable<>), "System.Collections.Generic.IEnumerable`1" },
			// Single-nested generic type (both in mscorlib)
			{ typeof(Action<object>), "System.Action`1[[System.Object]]" },
			// Single-nested generic type (non-mscorlib)
			{ typeof(TheoryData<FactAttribute>), "Xunit.TheoryData`1[[Xunit.FactAttribute,xunit.v3.core]],xunit.v3.core" },
			// Multiply-nested generic types
			{ typeof(Action<Tuple<object, FactAttribute>, string>), "System.Action`2[[System.Tuple`2[[System.Object],[Xunit.FactAttribute,xunit.v3.core]]],[System.String]]" },
			// Generics and arrays, living together, like cats and dogs
			{ typeof(Action<FactAttribute[,][]>[][,]), "System.Action`1[[Xunit.FactAttribute[][,],xunit.v3.core]][,][]" },
		};

		[Theory]
		[MemberData(nameof(TypeSerializationData))]
		public static void TypeToSerializedName(
			Type type,
			string expectedName)
		{
			var name = SerializationHelper.TypeToSerializedTypeName(type);

			Assert.Equal(expectedName, name);
		}

		[Theory]
		[MemberData(nameof(TypeSerializationData))]
		public static void SerializedTypeNameToType(
			Type expectedType,
			string name)
		{
			var deserializedType = SerializationHelper.SerializedTypeNameToType(name);

			Assert.Same(expectedType, deserializedType);
		}
	}

	static string ToBase64(string value)
	{
		var bytes = Encoding.UTF8.GetBytes(value);
		return Convert.ToBase64String(bytes);
	}

	enum MyEnum
	{
		MyValue = 123
	}

	enum MyUnsignedEnum : ulong
	{ }

	class MySerializable : IXunitSerializable
	{
		public int P1;
		public string? P2;
		public decimal P3;

		public MySerializable()
		{ }

		public MySerializable(
			int p1,
			string p2,
			decimal p3)
		{
			P1 = p1;
			P2 = p2;
			P3 = p3;
		}

		public void Deserialize(IXunitSerializationInfo info)
		{
			P1 = info.GetValue<int>("p1");
			P2 = info.GetValue<string>("p2");
			P3 = info.GetValue<decimal>("p3");
		}

		public void Serialize(IXunitSerializationInfo info)
		{
			info.AddValue("p1", P1);
			info.AddValue("p2", P2);
			info.AddValue("p3", P3);
		}
	}

	interface IMyCustomType
	{
		int Age { get; }
		string Name { get; }
	}

	sealed class MyCustomType : IXunitSerializable, IMyCustomType
	{
		public required int Age { get; set; }
		public required string Name { get; set; }

		public void Deserialize(IXunitSerializationInfo info) =>
			throw new NotImplementedException();

		public void Serialize(IXunitSerializationInfo info) =>
			throw new NotImplementedException();
	}

	class MyCustomTypeSerializer : IXunitSerializer
	{
		public object Deserialize(
			Type type,
			string serializedValue)
		{
			var pieces = serializedValue?.Split([':'], 2);
			if (pieces is null || pieces.Length != 2)
				throw new ArgumentException($"Improperly formatted serialized value '{serializedValue ?? "null"}'");

			return new MyCustomType { Age = int.Parse(pieces[0]), Name = pieces[1] };
		}

		public bool IsSerializable(
			Type type,
			object? value,
			[NotNullWhen(false)] out string? failureReason)
		{
			if (type != typeof(MyCustomType))
			{
				failureReason = string.Format(
					CultureInfo.CurrentCulture,
					"Serializer '{0}' cannot serialize type '{1}' because it is not '{2}'",
					GetType().SafeName(),
					type.SafeName(),
					typeof(MyCustomType).SafeName()
				);
				return false;
			}

			failureReason = null;
			return true;
		}

		public string Serialize(object value)
		{
			if (value is not MyCustomType myCustomType)
				throw new ArgumentException($"Tried to serialize a value of type '{value?.GetType().FullName ?? "(null)"}'");

			return $"{myCustomType.Age}:{myCustomType.Name}";
		}
	}

	class MyUnserializableSerializer : IXunitSerializer
	{
		public object Deserialize(Type type, string serializedValue) => throw new NotSupportedException();
		public bool IsSerializable(Type type, object? value, [NotNullWhen(false)] out string? failureReason)
		{
			failureReason = "I always fail";
			return false;
		}
		public string Serialize(object value) => "unused";
	}

	class Unserializable { }

	class ThrowingCtor
	{
		public ThrowingCtor() =>
			throw new DivideByZeroException();
	}

#if NETFRAMEWORK
	class CustomGACEnumSerializer : IXunitSerializer
	{
		public object Deserialize(Type type, string serializedValue)
		{
			if (type == typeof(PerformanceCounterType))
				return (PerformanceCounterType)Enum.Parse(typeof(PerformanceCounterType), serializedValue);

			throw new NotSupportedException($"Custom deserialization (of type {type.FullName}) is not currently supported");
		}

		public bool IsSerializable(
			Type type,
			object? value,
			[NotNullWhen(false)] out string? failureReason)
		{
			if (type == typeof(PerformanceCounterType))
			{
				failureReason = null;
				return true;
			}

			failureReason = $"Theory data of type {type.FullName} is not currently supported.";
			return false;
		}

		public string Serialize(object value)
		{
			if (value is PerformanceCounterType performanceCounterType)
				return ((int)performanceCounterType).ToString();

			throw new NotSupportedException($"Custom serialization (of type {value.GetType().FullName}) is not currently supported.");
		}
	}
#endif

#if NET8_0_OR_GREATER

	class FormattableAndParsableStringWrapper(string value) :
		IFormattable, IParsable<FormattableAndParsableStringWrapper>
	{
		public string Value =>
			value;

		public static FormattableAndParsableStringWrapper Parse(string s, IFormatProvider? provider) =>
			new(s);

		public static bool TryParse(
			[NotNullWhen(true)] string? s,
			IFormatProvider? provider,
			[MaybeNullWhen(false)] out FormattableAndParsableStringWrapper result)
		{
			if (s is null)
			{
				result = null;
				return false;
			}

			result = new(s);
			return true;
		}

		public string ToString(
			string? format,
			IFormatProvider? formatProvider) =>
				Value;
	}

	interface IParsableWrapper<T> : IFormattable, IParsable<T>
		where T : IParsable<T>
	{
		public string Value { get; }

		static T IParsable<T>.Parse(
			string s,
			IFormatProvider? provider)
		{
			if (!T.TryParse(s, provider, out var result))
				throw new InvalidOperationException();

			return result;
		}

		string IFormattable.ToString(
			string? format,
			IFormatProvider? formatProvider) =>
				Value;
	}

	class FormattableAndParsableViaWrapperInterface(string value) :
		IFormattable, IParsableWrapper<FormattableAndParsableViaWrapperInterface>
	{
		public string Value =>
			value;

		static bool IParsable<FormattableAndParsableViaWrapperInterface>.TryParse(
			[NotNullWhen(true)] string? s,
			IFormatProvider? provider,
			[MaybeNullWhen(false)] out FormattableAndParsableViaWrapperInterface result)
		{
			if (s is null)
			{
				result = null;
				return false;
			}

			result = new(s);
			return true;
		}
	}

#endif  // NET8_0_OR_GREATER

	readonly union MixedSerializableUnion(string, int, Unserializable);

	// Sample custom union from https://learn.microsoft.com/dotnet/csharp/language-reference/builtin-types/union#non-boxing-access-pattern
	// In reality, we always use .Value and ignore .HasValue/.TryGetValue, so we throw in .TryGetValue to illustrate this.
	public readonly struct IntOrBoolUnion : IUnion
	{
		readonly int intValue;
		readonly bool boolValue;
		readonly byte tag; // 0 = none, 1 = int, 2 = bool

		public IntOrBoolUnion(int? value)
		{
			if (value.HasValue)
			{
				intValue = value.Value;
				tag = 1;
			}
		}

		public IntOrBoolUnion(bool? value)
		{
			if (value.HasValue)
			{
				boolValue = value.Value;
				tag = 2;
			}
		}

		public object? Value => tag switch
		{
			1 => intValue,
			2 => boolValue,
			_ => null
		};

		public bool HasValue => tag != 0;

		public bool TryGetValue(out int value) => throw new NotSupportedException("This should not be called");
		public bool TryGetValue(out bool value) => throw new NotSupportedException("This should not be called");
	}

	public class ClassUnion : IUnion
	{
		ClassUnion() { }

		public ClassUnion(int value)
		{
			Value = value;
		}

		public static ClassUnion Empty() => new();

		public object? Value { get; set; }
	}

	class TestableSerializationHelper : SerializationHelper
	{
		public TestableSerializationHelper(params IRegisterXunitSerializerAttribute[] serializers) =>
			AddSerializers(serializers, Warnings);

		public List<string> Warnings { get; } = [];

		public new IXunitSerializer? FindXunitSerializer(Type type) =>
			base.FindXunitSerializer(type);

		public new static TestableSerializationHelper Instance { get; } = new(
#if NETFRAMEWORK
			new RegisterXunitSerializerAttribute(typeof(CustomGACEnumSerializer), typeof(PerformanceCounterType)),
#endif
			new RegisterXunitSerializerAttribute(typeof(MyCustomTypeSerializer), typeof(MyCustomType)),
			new RegisterXunitSerializerAttribute(typeof(MyUnserializableSerializer), typeof(Unserializable))
		);
	}
}
