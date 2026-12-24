using System.Reflection;

namespace RevitMCPCommandSet.Utils
{
    /// <summary>
    /// Answers "does this type or member exist, and what is its signature" from the assemblies that are actually
    /// loaded, so the answer always matches the running Revit version.
    /// </summary>
    /// <remarks>Has no Revit dependencies so it can be tested outside Revit.</remarks>
    public sealed class ApiLookup
    {
        private const int MaxSuggestions = 15;
        private const BindingFlags Declared =
            BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        private readonly List<Type> _types;

        public ApiLookup(IEnumerable<Assembly> assemblies)
        {
            _types = assemblies
                .SelectMany(LoadableTypes)
                .Where(t => t.IsPublic || t.IsNestedPublic)
                .OrderBy(t => t.FullName, StringComparer.Ordinal)
                .ToList();
        }

        public sealed class Result
        {
            public bool Found { get; set; }
            public string Message { get; set; }
            public List<TypeInfo> Types { get; set; } = new List<TypeInfo>();
            public List<string> Suggestions { get; set; } = new List<string>();
        }

        public sealed class TypeInfo
        {
            public string Name { get; set; }
            public string Kind { get; set; }
            public List<string> BaseTypes { get; set; } = new List<string>();
            public string Obsolete { get; set; }
            public List<MemberEntry> Members { get; set; } = new List<MemberEntry>();
            public int TotalMembers { get; set; }
            public bool Truncated { get; set; }
        }

        public sealed class MemberEntry
        {
            public string Kind { get; set; }
            public string Signature { get; set; }
            public string DeclaredIn { get; set; }
            public string Obsolete { get; set; }
        }

        /// <param name="query">A type ("Wall"), a member of a type ("Wall.Create") or a member alone ("NewElbowFitting").</param>
        /// <param name="filter">Optional text the listed member names must contain.</param>
        /// <param name="maxMembers">Most members to list for each type.</param>
        public Result Find(string query, string filter, int maxMembers)
        {
            query = (query ?? "").Trim();
            if (query.Length == 0)
            {
                throw new ArgumentException("query is required, e.g. 'Wall', 'Wall.Create' or 'NewElbowFitting'.");
            }

            List<Type> types = FindTypes(query);
            if (types.Count > 0)
            {
                return Describe(types, member => Contains(member.Name, filter), maxMembers, includeInherited: !string.IsNullOrEmpty(filter));
            }

            int dot = query.LastIndexOf('.');
            string memberName = query.Substring(dot + 1);
            List<Type> owners = dot > 0 ? FindTypes(query.Substring(0, dot)) : new List<Type>();
            if (owners.Count > 0)
            {
                Result result = Describe(
                    owners,
                    member => string.Equals(DisplayName(member), memberName, StringComparison.OrdinalIgnoreCase),
                    maxMembers,
                    includeInherited: true);
                result.Types.RemoveAll(t => t.TotalMembers == 0);
                if (result.Types.Count > 0)
                {
                    return result;
                }

                return new Result
                {
                    Message = $"{string.Join(", ", owners.Select(t => t.FullName))} has no public member named '{memberName}' in this Revit version.",
                    Suggestions = owners
                        .SelectMany(t => Members(t, true))
                        .Select(DisplayName)
                        .Distinct()
                        .Where(name => IsSimilar(name, memberName))
                        .OrderBy(name => name, StringComparer.Ordinal)
                        .Take(MaxSuggestions)
                        .ToList()
                };
            }

            // A member name on its own: find the types that declare it.
            List<Type> declaring = _types
                .Where(t => t.GetMembers(Declared).Any(m => string.Equals(m.Name, memberName, StringComparison.OrdinalIgnoreCase)))
                .ToList();
            if (dot < 0 && declaring.Count > 0)
            {
                Result result = Describe(
                    declaring.Take(MaxSuggestions).ToList(),
                    member => string.Equals(member.Name, memberName, StringComparison.OrdinalIgnoreCase),
                    maxMembers,
                    includeInherited: false);
                if (declaring.Count > MaxSuggestions)
                {
                    result.Message = $"{declaring.Count} types declare '{memberName}'; showing the first {MaxSuggestions}. Ask for 'Type.{memberName}' to narrow it down.";
                }

                return result;
            }

            string typeName = dot > 0 ? query.Substring(0, dot) : query;
            typeName = typeName.Substring(typeName.LastIndexOf('.') + 1);
            return new Result
            {
                Message = $"Nothing named '{query}' exists in this Revit version's public API.",
                Suggestions = _types
                    .Where(t => IsSimilar(t.Name, typeName))
                    .OrderBy(t => t.Name.Length)
                    .Take(MaxSuggestions)
                    .Select(t => t.FullName)
                    .ToList()
            };
        }

        private List<Type> FindTypes(string name)
        {
            foreach (StringComparison comparison in new[] { StringComparison.Ordinal, StringComparison.OrdinalIgnoreCase })
            {
                List<Type> exact = _types.Where(t => string.Equals(FullName(t), name, comparison)).ToList();
                if (exact.Count > 0)
                {
                    return exact;
                }

                List<Type> bySuffix = _types.Where(t => FullName(t).EndsWith("." + name, comparison)).ToList();
                if (bySuffix.Count > 0)
                {
                    return bySuffix;
                }
            }

            return new List<Type>();
        }

        private static Result Describe(List<Type> types, Func<MemberInfo, bool> matches, int maxMembers, bool includeInherited)
        {
            return new Result
            {
                Found = true,
                Types = types.Select(type =>
                {
                    List<MemberInfo> members = Members(type, includeInherited, matches).ToList();
                    return new TypeInfo
                    {
                        Name = FullName(type),
                        Kind = KindOf(type),
                        BaseTypes = BaseTypes(type).Select(FullName).ToList(),
                        Obsolete = ObsoleteMessage(type),
                        TotalMembers = members.Count,
                        Truncated = members.Count > maxMembers,
                        Members = members.Take(maxMembers).Select(m => new MemberEntry
                        {
                            Kind = m.MemberType.ToString().ToLowerInvariant(),
                            Signature = Signature(m),
                            DeclaredIn = m.DeclaringType == type ? null : FullName(m.DeclaringType),
                            Obsolete = ObsoleteMessage(m)
                        }).ToList()
                    };
                }).ToList()
            };
        }

        private static IEnumerable<MemberInfo> Members(Type type, bool includeInherited, Func<MemberInfo, bool> matches = null)
        {
            if (type.IsEnum)
            {
                return type.GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => matches == null || matches(f));
            }

            IEnumerable<Type> sources = new[] { type };
            if (includeInherited)
            {
                sources = sources.Concat(type.IsInterface ? type.GetInterfaces() : BaseTypes(type));
            }

            // Constructors aren't inherited. Property and event accessors are special-name methods; operators too.
            return sources
                .SelectMany(t => t.GetMembers(Declared))
                .Where(m => !(m is MethodBase method) || method.IsConstructor ? m.MemberType != MemberTypes.Constructor || m.DeclaringType == type : !method.IsSpecialName)
                .Where(m => m.MemberType != MemberTypes.NestedType && (matches == null || matches(m)))
                .GroupBy(m => Signature(m))
                .Select(g => g.First())
                .OrderBy(m => m.MemberType)
                .ThenBy(m => m.Name, StringComparer.Ordinal);
        }

        private static IEnumerable<Type> BaseTypes(Type type)
        {
            for (Type t = type.BaseType; t != null && t.FullName != "System.Object" && t.FullName != "System.ValueType" && t.FullName != "System.Enum"; t = t.BaseType)
            {
                yield return t;
            }
        }

        private static string Signature(MemberInfo member)
        {
            try
            {
                return ReadSignature(member);
            }
            catch (Exception ex) when (ex is System.IO.IOException || ex is TypeLoadException || ex is BadImageFormatException)
            {
                // The signature uses a type from an assembly that isn't available. Still list the member.
                return $"{member.Name} (signature unavailable: {ex.Message})";
            }
        }

        private static string ReadSignature(MemberInfo member)
        {
            switch (member)
            {
                case ConstructorInfo constructor:
                    return $"new {ShortName(constructor.DeclaringType)}({Parameters(constructor.GetParameters())})";
                case MethodInfo method:
                    return $"{(method.IsStatic ? "static " : "")}{ShortName(method.ReturnType)} {method.Name}({Parameters(method.GetParameters())})";
                case PropertyInfo property:
                    MethodInfo getter = property.GetGetMethod();
                    MethodInfo setter = property.GetSetMethod();
                    ParameterInfo[] index = property.GetIndexParameters();
                    return $"{((getter ?? setter)?.IsStatic == true ? "static " : "")}{ShortName(property.PropertyType)} {property.Name}" +
                        (index.Length > 0 ? $"[{Parameters(index)}]" : "") +
                        $" {{ {(getter != null ? "get; " : "")}{(setter != null ? "set; " : "")}}}";
                case FieldInfo field:
                    return field.DeclaringType.IsEnum
                        ? field.Name
                        : $"{(field.IsStatic ? "static " : "")}{ShortName(field.FieldType)} {field.Name}";
                case EventInfo e:
                    return $"event {ShortName(e.EventHandlerType)} {e.Name}";
                default:
                    return member.Name;
            }
        }

        private static string Parameters(IEnumerable<ParameterInfo> parameters) =>
            string.Join(", ", parameters.Select(p =>
                (p.ParameterType.IsByRef ? (p.IsOut ? "out " : "ref ") : "") +
                ShortName(p.ParameterType) + " " + p.Name + (p.IsOptional ? " (optional)" : "")));

        private static string ShortName(Type type)
        {
            if (type.IsByRef)
            {
                return ShortName(type.GetElementType());
            }

            if (type.IsArray)
            {
                return ShortName(type.GetElementType()) + "[]";
            }

            if (!type.IsGenericType)
            {
                return type.Name;
            }

            int tick = type.Name.IndexOf('`');
            string name = tick < 0 ? type.Name : type.Name.Substring(0, tick);
            return $"{name}<{string.Join(", ", type.GetGenericArguments().Select(ShortName))}>";
        }

        private static string DisplayName(MemberInfo member) =>
            member is ConstructorInfo ? member.DeclaringType.Name : member.Name;

        // Nested types read "Outer+Inner" in reflection but "Outer.Inner" in code.
        private static string FullName(Type type) => (type.FullName ?? type.Name).Replace('+', '.');

        private static string KindOf(Type type) =>
            type.IsEnum ? "enum"
            : type.IsInterface ? "interface"
            : type.IsValueType ? "struct"
            : type.IsAbstract && type.IsSealed ? "static class"
            : type.IsAbstract ? "abstract class"
            : "class";

        /// <summary>Null when the member isn't obsolete.</summary>
        private static string ObsoleteMessage(MemberInfo member)
        {
            // Attribute data rather than the attribute itself, which would run code from the inspected assembly.
            CustomAttributeData attribute = member.GetCustomAttributesData()
                .FirstOrDefault(a => a.AttributeType.FullName == "System.ObsoleteAttribute");
            if (attribute == null)
            {
                return null;
            }

            return attribute.ConstructorArguments.Count > 0 && attribute.ConstructorArguments[0].Value is string message
                ? message
                : "Obsolete";
        }

        private static bool Contains(string text, string part) =>
            string.IsNullOrEmpty(part) || text.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;

        private static bool IsSimilar(string name, string wanted) =>
            wanted.Length > 0 && (Contains(name, wanted) || (name.Length > 3 && Contains(wanted, name)));

        private static IEnumerable<Type> LoadableTypes(Assembly assembly)
        {
            try
            {
                return assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException ex)
            {
                return ex.Types.Where(t => t != null);
            }
        }
    }
}
