using System.Reflection;

namespace Xunit.Sdk;

internal sealed class UnionSerializer : IXunitSerializer
{
	const string NotSupported = "Type System.Runtime.CompilerServices.IUnion is not supported on the current platform";

	static readonly Type? iUnion =
		Type.GetType("System.Runtime.CompilerServices.IUnion") ??
		// Fall back to loaded-assembly lookup to support polyfilling the union types
		AppDomain
			.CurrentDomain
			.GetAssemblies()
			.Where(a => !a.IsDynamic)
			.Select(a => a.GetType("System.Runtime.CompilerServices.IUnion"))
			.FirstOrDefault(t => t is not null);

	static readonly PropertyInfo? iUnionValue = iUnion?.GetRuntimeProperty("Value");

	public static bool IsSupported =>
		iUnion is not null && iUnionValue is not null;

	public static Type UnionType =>
		iUnion ?? throw new InvalidOperationException(NotSupported);

	public object Deserialize(
		Type type,
		string serializedValue)
	{
		if (iUnion is null || iUnionValue is null)
			throw new InvalidOperationException(NotSupported);

		if (!iUnion.IsAssignableFrom(type))
			throw new ArgumentException(TypeIsNotUnion(type, iUnion), nameof(type));

		var unionValue = SerializationHelper.Instance.Deserialize(serializedValue);
		var result = default(object);

		try
		{
			result = Activator.CreateInstance(type, unionValue is null ? [] : [unionValue]);
		}
		catch { }

		if (result is not null)
			return result;

		if (unionValue is null)
			throw new ArgumentException(TypeDoesNotHaveEmptyConstructor(type), nameof(type));

		throw new ArgumentException(TypeDoesNotHaveConstructor(type, unionValue.GetType()), nameof(type));
	}

	public bool IsSerializable(
		Type type,
		object? value,
		[NotNullWhen(false)] out string? failureReason)
	{
		if (iUnion is null || iUnionValue is null)
		{
			failureReason = NotSupported;
			return false;
		}

		if (!iUnion.IsAssignableFrom(type))
		{
			failureReason = TypeIsNotUnion(type, iUnion);
			return false;
		}

		var isSerializable = true;
		failureReason = null;

		if (value is not null)
		{
			var unionValue = iUnionValue.GetValue(value);

			if (unionValue is not null)
			{
				isSerializable = SerializationHelper.Instance.IsSerializable(unionValue);
				failureReason = isSerializable ? null : UnionValueTypeIsNotSerializable(type, unionValue.GetType());
			}
		}

		return isSerializable;
	}

	public string Serialize(object value)
	{
		if (iUnion is null || iUnionValue is null)
			throw new InvalidOperationException(NotSupported);

		var type = value.GetType();

		if (!iUnion.IsAssignableFrom(type))
			throw new ArgumentException(TypeIsNotUnion(type, iUnion), nameof(value));

		var unionValue = iUnionValue.GetValue(value);
		return SerializationHelper.Instance.Serialize(unionValue);
	}

	static string TypeDoesNotHaveConstructor(
		Type unionType,
		Type unionValueType) =>
			string.Format(
				CultureInfo.CurrentCulture,
				"Union type '{0}' must have a public single-parameter constructor which accepts union value type '{1}'",
				ArgumentFormatter.FormatTypeName(unionType, true),
				ArgumentFormatter.FormatTypeName(unionValueType, true)
			);

	static string TypeDoesNotHaveEmptyConstructor(Type unionType) =>
		string.Format(
			CultureInfo.CurrentCulture,
			"Union type '{0}' must have a public parameterless constructor to deserialize a null union value",
			ArgumentFormatter.FormatTypeName(unionType, true)
		);

	static string TypeIsNotUnion(
		Type type,
		Type unionType) =>
			string.Format(
				CultureInfo.CurrentCulture,
				"Type '{0}' does not implement union interface '{1}'",
				ArgumentFormatter.FormatTypeName(type, true),
				ArgumentFormatter.FormatTypeName(unionType, true)
			);

	static string UnionValueTypeIsNotSerializable(
		Type unionType,
		Type unionValueType) =>
			string.Format(
				CultureInfo.CurrentCulture,
				"Union type '{0}' contains value type '{1}' which is not serializable",
				ArgumentFormatter.FormatTypeName(unionType, true),
				ArgumentFormatter.FormatTypeName(unionValueType, true)
			);
}
