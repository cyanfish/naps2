using System.Collections;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Xml;
using System.Xml.Serialization;
using NAPS2.Util;

namespace NAPS2.Serialization;

public abstract class XmlSerializer
{
    // NAPS2 apps are published with TrimMode=partial, which doesn't trim NAPS2 assemblies, so the serialized NAPS2
    // types keep their members. Members of framework types that are created via reflection are kept with
    // DynamicDependency.
    internal const string TrimJustification = "Serialized types aren't trimmed";

    protected static readonly XNamespace Xsi = "http://www.w3.org/2001/XMLSchema-instance";

    protected static readonly Dictionary<Type, CustomXmlSerializer> CustomSerializerCache = new();

    protected static readonly Dictionary<Type, List<CustomXmlTypes>> CustomTypesCache = new();

    protected static readonly List<Type> ArrayLikeTypes =
    [
        typeof(List<>),
        typeof(HashSet<>),
        typeof(ImmutableList<>),
        typeof(ImmutableHashSet<>)
    ];

    protected static readonly Dictionary<Type, XmlTypeInfo> TypeInfoCache = new()
    {
        { typeof(char), new XmlTypeInfo { CustomSerializer = new CharSerializer() } },
        { typeof(string), new XmlTypeInfo { CustomSerializer = new StringSerializer() } },
        { typeof(bool), new XmlTypeInfo { CustomSerializer = new BooleanSerializer() } },
        { typeof(byte), new XmlTypeInfo { CustomSerializer = new ByteSerializer() } },
        { typeof(sbyte), new XmlTypeInfo { CustomSerializer = new SByteSerializer() } },
        { typeof(short), new XmlTypeInfo { CustomSerializer = new Int16Serializer() } },
        { typeof(ushort), new XmlTypeInfo { CustomSerializer = new UInt16Serializer() } },
        { typeof(int), new XmlTypeInfo { CustomSerializer = new Int32Serializer() } },
        { typeof(uint), new XmlTypeInfo { CustomSerializer = new UInt32Serializer() } },
        { typeof(long), new XmlTypeInfo { CustomSerializer = new Int64Serializer() } },
        { typeof(ulong), new XmlTypeInfo { CustomSerializer = new UInt64Serializer() } },
        { typeof(float), new XmlTypeInfo { CustomSerializer = new SingleSerializer() } },
        { typeof(double), new XmlTypeInfo { CustomSerializer = new DoubleSerializer() } },
        { typeof(decimal), new XmlTypeInfo { CustomSerializer = new DecimalSerializer() } },
        { typeof(IntPtr), new XmlTypeInfo { CustomSerializer = new IntPtrSerializer() } },
        { typeof(UIntPtr), new XmlTypeInfo { CustomSerializer = new UIntPtrSerializer() } },
        { typeof(List<>), new XmlTypeInfo { CustomSerializer = new CollectionSerializer() } },
        { typeof(HashSet<>), new XmlTypeInfo { CustomSerializer = new SetSerializer() } },
        { typeof(Dictionary<,>), new XmlTypeInfo { CustomSerializer = new DictionarySerializer() } },
        { typeof(ImmutableList<>), new XmlTypeInfo { CustomSerializer = new CollectionSerializer() } },
        { typeof(ImmutableHashSet<>), new XmlTypeInfo { CustomSerializer = new SetSerializer() } },
        { typeof(DateTime), new XmlTypeInfo { CustomSerializer = new DateTimeSerializer() } },
        { typeof(Guid), new XmlTypeInfo { CustomSerializer = new GuidSerializer() } },
        { typeof(Nullable<>), new XmlTypeInfo { CustomSerializer = new NullableSerializer() } },
    };

    private static readonly Dictionary<string, Type> PrimitiveTypesByElementName =
        TypeInfoCache.Where(x => !x.Key.IsGenericTypeDefinition)
            .ToDictionary(x => GetElementNameForType(x.Key), x => x.Key);

    public static void RegisterCustomSerializer<T>(CustomXmlSerializer<T> customSerializer) where T : notnull
    {
        RegisterCustomSerializer(typeof(T), customSerializer);
    }

    public static void RegisterCustomSerializer(Type type, CustomXmlSerializer customSerializer)
    {
        lock (TypeInfoCache)
        {
            CustomSerializerCache[type] = customSerializer;
        }
    }

    public static void RegisterCustomTypes<T>(CustomXmlTypes<T> customTypes)
    {
        RegisterCustomTypes(typeof(T), customTypes);
    }

    public static void RegisterCustomTypes(Type type, CustomXmlTypes customTypes)
    {
        lock (TypeInfoCache)
        {
            CustomTypesCache.GetOrSet(type, []).Add(customTypes);
        }
    }

    protected static XElement SerializeInternal(object? obj, XElement element, Type type)
    {
        if (obj == null)
        {
            element.SetAttributeValue(Xsi + "nil", "true");
            return element;
        }

        var actualType = Nullable.GetUnderlyingType(type) != null ? type : obj.GetType();
        if (actualType != type)
        {
            element.SetAttributeValue(Xsi + "type", actualType.Name);
        }
        var typeInfo = GetTypeInfo(actualType);

        if (typeInfo.CustomSerializer != null)
        {
            typeInfo.CustomSerializer.SerializeObject(obj, element, type);
        }
        else
        {
            foreach (var propInfo in typeInfo.Properties!)
            {
                var child = SerializeInternal(propInfo.Getter(obj), new XElement(propInfo.Property.Name),
                    propInfo.Property.PropertyType);
                element.Add(child);
            }
        }

        return element;
    }

    protected static object? DeserializeInternal(XElement element, Type type)
    {
        if (element.Attribute(Xsi + "nil")?.Value == "true")
        {
            return null;
        }
        return DeserializeInternalNonNull(element, type);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2067", Justification = TrimJustification)]
    [UnconditionalSuppressMessage("Trimming", "IL2072", Justification = TrimJustification)]
    protected static object DeserializeInternalNonNull(XElement element, Type type)
    {
        var actualTypeName = element.Attribute(Xsi + "type")?.Value;
        var actualType = type;
        if (actualTypeName != null)
        {
            actualType = FindType(type, actualTypeName);
            if (actualType == null)
            {
                throw new InvalidOperationException(
                    $"Could not find type {actualTypeName} with base type {type.FullName}");
            }
        }
        var typeInfo = GetTypeInfo(actualType);
        if (typeInfo.CustomSerializer != null)
        {
            return typeInfo.CustomSerializer.DeserializeObject(element, actualType);
        }
        object obj;
        try
        {
            obj = Activator.CreateInstance(actualType, true)!;
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Could not create type for deserialization: {actualType.FullName}",
                ex);
        }
        foreach (var propInfo in typeInfo.Properties!)
        {
            // TODO: Detect unmapped elements
            var child = element.Element(propInfo.Property.Name);
            if (child != null)
            {
                var childObj = DeserializeInternal(child, propInfo.Property.PropertyType);
                propInfo.Setter(obj, childObj);
            }
        }
        return obj;
    }

    protected static Type? FindType(Type baseType, string actualTypeName)
    {
        lock (TypeInfoCache)
        {
            return PrimitiveTypesByElementName.Get(actualTypeName) ??
                   GetTypeInfo(baseType).KnownTypesByElementName.Get(actualTypeName);
        }
    }

    protected static string GetElementNameForType(Type type)
    {
        var xmlNameAttribute = type.GetCustomAttributes(typeof(XmlTypeAttribute)).Cast<XmlTypeAttribute>()
            .FirstOrDefault();
        if (xmlNameAttribute != null)
        {
            return xmlNameAttribute.TypeName;
        }
        if (type.IsArray)
        {
            return "ArrayOf" + GetElementNameForType(type.GetElementType()!);
        }
        if (type.IsGenericType)
        {
            string baseName;
            if (ArrayLikeTypes.Contains(type.GetGenericTypeDefinition()))
            {
                baseName = "Array";
            }
            else
            {
                var backtickIndex = type.Name.IndexOf('`');
                baseName = type.Name.Substring(0, backtickIndex);
            }
            return baseName + "Of" + string.Join("", type.GetGenericArguments().Select(GetElementNameForType));
        }
        return type.Name;
    }

    [UnconditionalSuppressMessage("Trimming", "IL2059", Justification = TrimJustification)]
    [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = TrimJustification)]
    protected static XmlTypeInfo GetTypeInfo(Type type)
    {
        lock (TypeInfoCache)
        {
            return TypeInfoCache.GetOrSet(type, () =>
            {
                RuntimeHelpers.RunClassConstructor(type.TypeHandle);
                var props = type.GetProperties(BindingFlags.Instance | BindingFlags.Public)
                    .Where(x => x.GetMethod != null && x.SetMethod != null &&
                                !x.GetCustomAttributes(typeof(XmlIgnoreAttribute)).Any())
                    .OrderBy(GetPropertyOrder)
                    .ToArray();
                var typeInfo = new XmlTypeInfo
                {
                    Properties = props.Select(x => new XmlPropertyInfo(x)).ToArray(),
                    CustomSerializer = GetCustomSerializer(type)
                };

                if (typeInfo.CustomSerializer == null)
                {
                    if (type.IsGenericType)
                    {
                        var baseType = type.GetGenericTypeDefinition();
                        typeInfo.CustomSerializer = TypeInfoCache.Get(baseType)?.CustomSerializer;
                    }
                    if (type.IsArray)
                    {
                        typeInfo.CustomSerializer = new ArraySerializer();
                    }
                    else if (type.IsEnum)
                    {
                        typeInfo.CustomSerializer = new EnumSerializer();
                    }
                }

                if (typeInfo.CustomSerializer == null)
                {
                    // Prevent infinite recursion by populating the partial type info
                    // Cycles in type info are ok (e.g. Node.Parent is a Node), just not in the actual objects
                    TypeInfoCache[type] = typeInfo;
                    var knownTypesFromPropertyTypes =
                        props.SelectMany(x => GetTypeInfo(x.PropertyType).KnownTypesByElementName);
                    var knownTypesFromActualType = GetKnownTypes(type);
                    var knownTypesFromAttributes = type.GetCustomAttributes<XmlIncludeAttribute>().Select(x => x.Type)
                        .WhereNotNull();
                    foreach (var kvp in knownTypesFromPropertyTypes)
                    {
                        typeInfo.KnownTypesByElementName.Add(kvp.Key, kvp.Value);
                    }
                    foreach (var knownType in knownTypesFromActualType.Concat(knownTypesFromAttributes))
                    {
                        typeInfo.KnownTypesByElementName.Add(GetElementNameForType(knownType), knownType);
                    }
                }

                return typeInfo;
            });
        }
    }

    private static int GetPropertyOrder(PropertyInfo prop)
    {
        return prop.GetCustomAttributes<XmlElementAttribute>().FirstOrDefault()?.Order ?? int.MaxValue;
    }

    protected static IEnumerable<Type> GetKnownTypes(Type type)
    {
        lock (TypeInfoCache)
        {
            return CustomTypesCache.Get(type)?.SelectMany(x => x.GetKnownTypes(type)) ?? Enumerable.Empty<Type>();
        }
    }

    protected static CustomXmlSerializer? GetCustomSerializer(Type type)
    {
        lock (TypeInfoCache)
        {
            return CustomSerializerCache.Get(type);
        }
    }

    protected class XmlTypeInfo
    {
        public XmlPropertyInfo[]? Properties { get; set; }

        public CustomXmlSerializer? CustomSerializer { get; set; }

        public Dictionary<string, Type> KnownTypesByElementName { get; set; } = new();
    }

    protected record XmlPropertyInfo(PropertyInfo Property)
    {
        public Func<object, object?> Getter { get; } = PropertyAccessors.GetGetter(Property);

        public Action<object, object?> Setter { get; } = PropertyAccessors.GetSetter(Property);
    }

    protected class CharSerializer : CustomXmlSerializer<char>
    {
        protected override void Serialize(char obj, XElement element)
        {
            element.Value = obj.ToString(CultureInfo.InvariantCulture);
        }

        protected override char Deserialize(XElement element)
        {
            return char.Parse(element.Value);
        }
    }

    protected class StringSerializer : CustomXmlSerializer<string>
    {
        protected override void Serialize(string obj, XElement element)
        {
            element.Value = obj;
        }

        protected override string Deserialize(XElement element)
        {
            return element.Value;
        }
    }

    protected class BooleanSerializer : CustomXmlSerializer<bool>
    {
        protected override void Serialize(bool obj, XElement element)
        {
            element.Value = obj ? "true" : "false";
        }

        protected override bool Deserialize(XElement element)
        {
            return bool.Parse(element.Value);
        }
    }

    protected class ByteSerializer : CustomXmlSerializer<byte>
    {
        protected override void Serialize(byte obj, XElement element)
        {
            element.Value = obj.ToString(CultureInfo.InvariantCulture);
        }

        protected override byte Deserialize(XElement element)
        {
            return byte.Parse(element.Value, CultureInfo.InvariantCulture);
        }
    }

    protected class SByteSerializer : CustomXmlSerializer<sbyte>
    {
        protected override void Serialize(sbyte obj, XElement element)
        {
            element.Value = obj.ToString(CultureInfo.InvariantCulture);
        }

        protected override sbyte Deserialize(XElement element)
        {
            return sbyte.Parse(element.Value, CultureInfo.InvariantCulture);
        }
    }

    protected class Int16Serializer : CustomXmlSerializer<short>
    {
        protected override void Serialize(short obj, XElement element)
        {
            element.Value = obj.ToString(CultureInfo.InvariantCulture);
        }

        protected override short Deserialize(XElement element)
        {
            return short.Parse(element.Value, CultureInfo.InvariantCulture);
        }
    }

    protected class UInt16Serializer : CustomXmlSerializer<ushort>
    {
        protected override void Serialize(ushort obj, XElement element)
        {
            element.Value = obj.ToString(CultureInfo.InvariantCulture);
        }

        protected override ushort Deserialize(XElement element)
        {
            return ushort.Parse(element.Value, CultureInfo.InvariantCulture);
        }
    }

    protected class Int32Serializer : CustomXmlSerializer<int>
    {
        protected override void Serialize(int obj, XElement element)
        {
            element.Value = obj.ToString(CultureInfo.InvariantCulture);
        }

        protected override int Deserialize(XElement element)
        {
            return int.Parse(element.Value, CultureInfo.InvariantCulture);
        }
    }

    protected class UInt32Serializer : CustomXmlSerializer<uint>
    {
        protected override void Serialize(uint obj, XElement element)
        {
            element.Value = obj.ToString(CultureInfo.InvariantCulture);
        }

        protected override uint Deserialize(XElement element)
        {
            return uint.Parse(element.Value, CultureInfo.InvariantCulture);
        }
    }

    protected class Int64Serializer : CustomXmlSerializer<long>
    {
        protected override void Serialize(long obj, XElement element)
        {
            element.Value = obj.ToString(CultureInfo.InvariantCulture);
        }

        protected override long Deserialize(XElement element)
        {
            return long.Parse(element.Value, CultureInfo.InvariantCulture);
        }
    }

    protected class UInt64Serializer : CustomXmlSerializer<ulong>
    {
        protected override void Serialize(ulong obj, XElement element)
        {
            element.Value = obj.ToString(CultureInfo.InvariantCulture);
        }

        protected override ulong Deserialize(XElement element)
        {
            return ulong.Parse(element.Value, CultureInfo.InvariantCulture);
        }
    }

    protected class SingleSerializer : CustomXmlSerializer<float>
    {
        protected override void Serialize(float obj, XElement element)
        {
            element.Value = obj.ToString(CultureInfo.InvariantCulture);
        }

        protected override float Deserialize(XElement element)
        {
            return float.Parse(element.Value, CultureInfo.InvariantCulture);
        }
    }

    protected class DoubleSerializer : CustomXmlSerializer<double>
    {
        protected override void Serialize(double obj, XElement element)
        {
            element.Value = obj.ToString(CultureInfo.InvariantCulture);
        }

        protected override double Deserialize(XElement element)
        {
            return double.Parse(element.Value, CultureInfo.InvariantCulture);
        }
    }

    protected class DecimalSerializer : CustomXmlSerializer<decimal>
    {
        protected override void Serialize(decimal obj, XElement element)
        {
            element.Value = obj.ToString(CultureInfo.InvariantCulture);
        }

        protected override decimal Deserialize(XElement element)
        {
            return decimal.Parse(element.Value, CultureInfo.InvariantCulture);
        }
    }

    protected class IntPtrSerializer : CustomXmlSerializer<IntPtr>
    {
        protected override void Serialize(IntPtr obj, XElement element)
        {
            element.Value = ((long) obj).ToString(CultureInfo.InvariantCulture);
        }

        protected override IntPtr Deserialize(XElement element)
        {
            return (IntPtr) long.Parse(element.Value, CultureInfo.InvariantCulture);
        }
    }

    protected class UIntPtrSerializer : CustomXmlSerializer<UIntPtr>
    {
        protected override void Serialize(UIntPtr obj, XElement element)
        {
            element.Value = ((ulong) obj).ToString(CultureInfo.InvariantCulture);
        }

        protected override UIntPtr Deserialize(XElement element)
        {
            return (UIntPtr) ulong.Parse(element.Value, CultureInfo.InvariantCulture);
        }
    }

    protected class ArraySerializer : CustomXmlSerializer
    {
        public override void SerializeObject(object obj, XElement element, Type type)
        {
            var itemType = type.GetElementType() ?? throw new ArgumentException("Not an array type");
            var list = (IList) obj;
            foreach (var item in list)
            {
                element.Add(SerializeInternal(item, new XElement(itemType.Name), itemType));
            }
        }

        public override object DeserializeObject(XElement element, Type type)
        {
            var itemType = type.GetElementType() ?? throw new ArgumentException("Not an array type");
            var elements = element.Elements().ToArray();
            var array = Array.CreateInstance(itemType, elements.Length);
            for (int i = 0; i < elements.Length; i++)
            {
                array.SetValue(DeserializeInternal(elements[i], itemType), i);
            }
            return array;
        }
    }

    protected class CollectionSerializer : CustomXmlSerializer
    {
        public override void SerializeObject(object obj, XElement element, Type type)
        {
            var itemType = GetItemType(type);
            foreach (var item in GetItemsToSerialize((IEnumerable) obj))
            {
                element.Add(SerializeInternal(item, new XElement(itemType.Name), itemType));
            }
        }

        protected virtual IEnumerable GetItemsToSerialize(IEnumerable collection) => collection;

        protected Type GetItemType(Type type)
        {
            if (type.IsGenericType)
            {
                var typeArgs = type.GetGenericArguments();
                if (typeArgs.Length != 1)
                {
                    throw new ArgumentException("Unexpected number of generic arguments for list type");
                }
                return typeArgs[0];
            }
            return typeof(object);
        }

        public override object DeserializeObject(XElement element, Type type)
        {
            var itemType = GetItemType(type);
            var items = element.Elements().Select(itemElement => DeserializeInternal(itemElement, itemType));
            return GetBuilder(type, itemType).Build(items);
        }

        private static readonly Dictionary<Type, CollectionBuilder> Builders = new();

        [UnconditionalSuppressMessage("Trimming", "IL2072", Justification = TrimJustification)]
        [DynamicDependency(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor, typeof(ListBuilder<>))]
        [DynamicDependency(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor, typeof(HashSetBuilder<>))]
        [DynamicDependency(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor,
            typeof(ImmutableListBuilder<>))]
        [DynamicDependency(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor,
            typeof(ImmutableHashSetBuilder<>))]
        private static CollectionBuilder GetBuilder(Type type, Type itemType)
        {
            lock (Builders)
            {
                return Builders.GetOrSet(type, () =>
                {
                    var collectionType = type.IsGenericType ? type.GetGenericTypeDefinition() : type;
                    var builderType =
                        collectionType == typeof(List<>) ? typeof(ListBuilder<>) :
                        collectionType == typeof(HashSet<>) ? typeof(HashSetBuilder<>) :
                        collectionType == typeof(ImmutableList<>) ? typeof(ImmutableListBuilder<>) :
                        collectionType == typeof(ImmutableHashSet<>) ? typeof(ImmutableHashSetBuilder<>) :
                        throw new ArgumentException($"Unsupported collection type: {type.FullName}");
                    return (CollectionBuilder) Activator.CreateInstance(builderType.MakeGenericType(itemType))!;
                });
            }
        }

        private abstract class CollectionBuilder
        {
            public abstract object Build(IEnumerable<object?> items);
        }

        private abstract class CollectionBuilder<T> : CollectionBuilder
        {
            protected static IEnumerable<T> Cast(IEnumerable<object?> items) =>
                items.Select(item => item is null ? default! : (T) item);
        }

        private sealed class ListBuilder<T> : CollectionBuilder<T>
        {
            public override object Build(IEnumerable<object?> items) => Cast(items).ToList();
        }

        private sealed class HashSetBuilder<T> : CollectionBuilder<T>
        {
            public override object Build(IEnumerable<object?> items) => new HashSet<T>(Cast(items));
        }

        private sealed class ImmutableListBuilder<T> : CollectionBuilder<T>
        {
            public override object Build(IEnumerable<object?> items) => ImmutableList.CreateRange(Cast(items));
        }

        private sealed class ImmutableHashSetBuilder<T> : CollectionBuilder<T>
        {
            public override object Build(IEnumerable<object?> items) => ImmutableHashSet.CreateRange(Cast(items));
        }
    }

    protected class SetSerializer : CollectionSerializer
    {
        // Sort the items to keep the serialized output consistent
        protected override IEnumerable GetItemsToSerialize(IEnumerable collection) =>
            collection.Cast<object?>().OrderBy(x => x?.ToString(), StringComparer.Ordinal);
    }

    protected class DictionarySerializer : CustomXmlSerializer
    {
        public override void SerializeObject(object obj, XElement element, Type type)
        {
            var typeArgs = type.GetGenericArguments();
            var dict = (IDictionary) obj;
            foreach (DictionaryEntry item in dict)
            {
                var itemElement = new XElement("Item");
                var keyElement = new XElement("Key");
                var valueElement = new XElement("Value");
                itemElement.Add(SerializeInternal(item.Key, keyElement, typeArgs[0]));
                itemElement.Add(SerializeInternal(item.Value, valueElement, typeArgs[1]));
                element.Add(itemElement);
            }
        }

        [UnconditionalSuppressMessage("Trimming", "IL2067", Justification = TrimJustification)]
        [DynamicDependency(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor, typeof(Dictionary<,>))]
        public override object DeserializeObject(XElement element, Type type)
        {
            var typeArgs = type.GetGenericArguments();
            var dict = (IDictionary) Activator.CreateInstance(type)!;
            foreach (var itemElement in element.Elements())
            {
                if (itemElement.Name != "Item")
                {
                    throw new ArgumentException("Expected item element");
                }
                var keyElement = itemElement.Element("Key") ?? throw new ArgumentException("Expected key element");
                var valueElement = itemElement.Element("Value") ??
                                   throw new ArgumentException("Expected value element");
                dict.Add(
                    DeserializeInternalNonNull(keyElement, typeArgs[0]),
                    DeserializeInternal(valueElement, typeArgs[1]));
            }
            return dict;
        }
    }

    protected class DateTimeSerializer : CustomXmlSerializer<DateTime>
    {
        protected override void Serialize(DateTime obj, XElement element)
        {
            element.Value = obj.ToString("O", CultureInfo.InvariantCulture);
        }

        protected override DateTime Deserialize(XElement element)
        {
            return DateTime.Parse(element.Value, CultureInfo.InvariantCulture);
        }
    }

    protected class GuidSerializer : CustomXmlSerializer<Guid>
    {
        protected override void Serialize(Guid obj, XElement element)
        {
            element.Value = obj.ToString();
        }

        protected override Guid Deserialize(XElement element)
        {
            return Guid.Parse(element.Value);
        }
    }

    protected class NullableSerializer : CustomXmlSerializer
    {
        public override void SerializeObject(object obj, XElement element, Type type)
        {
            SerializeInternal(obj, element, Nullable.GetUnderlyingType(type)!);
        }

        public override object DeserializeObject(XElement element, Type type)
        {
            return DeserializeInternalNonNull(element, Nullable.GetUnderlyingType(type)!);
        }
    }

    protected class EnumSerializer : CustomXmlSerializer
    {
        public override void SerializeObject(object? obj, XElement element, Type type)
        {
            element.Value = obj!.ToString()!;
        }

        public override object DeserializeObject(XElement element, Type type)
        {
            if (!type.IsDefined(typeof(FlagsAttribute), false))
            {
                return Enum.Parse(type, element.Value);
            }
            long flags = 0;
            foreach (var part in element.Value.Split(','))
            {
                var name = part.Trim();
                if (Enum.IsDefined(type, name))
                {
                    flags |= Convert.ToInt64(Enum.Parse(type, name));
                }
            }
            return Enum.ToObject(type, flags);
        }
    }
}

public class XmlSerializer<T> : XmlSerializer, ISerializer<T>
{
    public void Serialize(Stream stream, T? obj)
    {
        using var writer = new XmlTextWriter(new StreamWriter(stream, new UTF8Encoding(false), 1024, true))
            { Formatting = Formatting.Indented };
        SerializeToXDocument(obj).Save(writer);
        writer.Dispose();
    }

    public XDocument SerializeToXDocument(T? obj)
    {
        var doc = new XDocument();
        var root = SerializeToXElement(obj, GetElementNameForType(typeof(T)));
        root.SetAttributeValue(XNamespace.Xmlns + "xsi", Xsi.NamespaceName);
        doc.Add(root);
        return doc;
    }

    public XElement SerializeToXElement(T? obj, string elementName)
    {
        return SerializeInternal(obj, new XElement(elementName), typeof(T));
    }

    public XElement SerializeToXElement(T? obj, XElement element)
    {
        return SerializeInternal(obj, element, typeof(T));
    }

    public T? Deserialize(Stream stream)
    {
        return DeserializeFromXDocument(XDocument.Load(stream));
    }

    public T? DeserializeFromXDocument(XDocument doc)
    {
        if (doc.Root?.Name != GetElementNameForType(typeof(T)))
        {
            throw new InvalidOperationException(
                $"Could not map XML element <{doc.Root?.Name}> to {typeof(T).FullName}. Expected <{GetElementNameForType(typeof(T))}>.");
        }
        return DeserializeFromXElement(doc.Root);
    }

    public T? DeserializeFromXElement(XElement element)
    {
        return (T?) DeserializeInternal(element, typeof(T));
    }
}