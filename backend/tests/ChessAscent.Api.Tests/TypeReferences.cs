using System.Reflection;
using System.Reflection.Emit;

namespace ChessAscent.Api.Tests;

/// <summary>One type that another type uses, and where it uses it.</summary>
/// <param name="Target">The type used: never an array, pointer or by-ref type, and never a generic parameter.</param>
/// <param name="Where">Where the use is, such as "the type of field _store", for a failure message.</param>
internal readonly record struct TypeReference(Type Target, string Where);

/// <summary>Every type a type uses, as far as reflection over its compiled form can see.</summary>
/// <remarks>
/// <para>
/// It reads the type's base type, interfaces, generic constraints and
/// attributes; the types of its fields, properties and events; the return
/// and parameter types of its methods and constructors; and in each method
/// body the types of its locals, the types its catch clauses catch, and
/// every type, method and field its instructions name. Each of those is
/// taken apart into the types it is built from, so <c>List&lt;Game[]&gt;</c>
/// yields <c>List&lt;T&gt;</c> and <c>Game</c>.
/// </para>
/// <para>
/// What it cannot see, because the compiler leaves no trace of it in the
/// assembly: a constant, whose value is copied to where it is used; an enum
/// member compared or passed as a value, which is copied as a number;
/// <c>nameof</c>, which becomes a string; a <c>using</c> directive or a doc
/// comment; and the signature behind a <c>calli</c> instruction, which C#
/// emits only for function pointers. Nor does it read the attributes on an
/// event or on a generic type's or method's type parameter. The source scan
/// in <see cref="DependencyDirectionTests"/> sees the first four, and those
/// attributes, where the namespace they come from is written in full.
/// </para>
/// </remarks>
// LEARN: Reflection works much as in Java: a Type is a Class<?>. GetFields,
// GetMethods and the rest take BindingFlags, which say which members to
// return. With no flags they are Java's getFields and getMethods (public
// members, inherited ones included); with the Declared flags below they are
// getDeclaredFields and getDeclaredMethods. Leave out both Instance and
// Static and they return nothing at all. Two things go further than Java's
// reflection. Generic type arguments are kept at run time (no erasure), so
// List<Game> is a type of its own whose GetGenericArguments() returns Game.
// And MethodBody.GetILAsByteArray returns a method's compiled instructions,
// which Java's reflection does not offer: there a tool reads the .class file
// with a bytecode library, as ArchUnit does with ASM. Here the instructions
// are read by hand: each opcode is one or two bytes, followed by an operand
// whose size the OpCode describes, and an operand that names a type, method
// or field is a metadata token that Module.ResolveMember turns back into the
// Type or MemberInfo.
internal static class TypeReferences
{
    private const BindingFlags Declared =
        BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    // Every opcode by its value. The two-byte opcodes all start with 0xFE,
    // so they are kept by their second byte.
    private static readonly OpCode?[] OneByteOpCodes = new OpCode?[0x100];
    private static readonly OpCode?[] TwoByteOpCodes = new OpCode?[0x100];

    static TypeReferences()
    {
        foreach (var field in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
        {
            var opCode = (OpCode)field.GetValue(null)!;
            var value = (ushort)opCode.Value;
            if (opCode.Size == 1)
            {
                OneByteOpCodes[value] = opCode;
            }
            else
            {
                TwoByteOpCodes[value & 0xFF] = opCode;
            }
        }
    }

    /// <summary>Every type <paramref name="type"/> uses, with where it uses it; the same type can appear more than once.</summary>
    /// <remarks>
    /// Nested types, the compiler's own among them (lambdas, iterators and
    /// async methods become nested classes), are types of their own, and are
    /// read when they are passed in.
    /// </remarks>
    public static IEnumerable<TypeReference> Of(Type type)
    {
        var found = new List<TypeReference>();
        void Add(Type? used, string where)
        {
            foreach (var part in Parts(used))
            {
                found.Add(new TypeReference(part, where));
            }
        }

        Add(type.BaseType, "its base type");
        foreach (var implemented in type.GetInterfaces())
        {
            Add(implemented, "an interface it implements");
        }

        AddConstraints(type.IsGenericTypeDefinition ? type.GetGenericArguments() : [], "a constraint on its type parameters", Add);
        AddAttributes(type.CustomAttributes, "an attribute on it", Add);

        foreach (var field in type.GetFields(Declared))
        {
            Add(field.FieldType, $"the type of field {field.Name}");
            AddAttributes(field.CustomAttributes, $"an attribute on field {field.Name}", Add);
        }

        foreach (var property in type.GetProperties(Declared))
        {
            Add(property.PropertyType, $"the type of property {property.Name}");
            foreach (var index in property.GetIndexParameters())
            {
                Add(index.ParameterType, $"an index of property {property.Name}");
            }

            AddAttributes(property.CustomAttributes, $"an attribute on property {property.Name}", Add);
        }

        foreach (var @event in type.GetEvents(Declared))
        {
            Add(@event.EventHandlerType, $"the type of event {@event.Name}");
        }

        foreach (var method in type.GetMethods(Declared).Cast<MethodBase>().Concat(type.GetConstructors(Declared)))
        {
            AddMethod(type, method, Add);
        }

        return found;
    }

    private static void AddMethod(Type type, MethodBase method, Action<Type?, string> add)
    {
        var name = method.Name;
        if (method is MethodInfo info)
        {
            add(info.ReturnType, $"the return type of {name}");
            AddAttributes(info.ReturnParameter.CustomAttributes, $"an attribute on the return of {name}", add);
            AddConstraints(info.IsGenericMethodDefinition ? info.GetGenericArguments() : [], $"a constraint on {name}'s type parameters", add);
        }

        foreach (var parameter in method.GetParameters())
        {
            add(parameter.ParameterType, $"parameter {parameter.Name} of {name}");
            AddAttributes(parameter.CustomAttributes, $"an attribute on parameter {parameter.Name} of {name}", add);
        }

        AddAttributes(method.CustomAttributes, $"an attribute on {name}", add);

        var body = method.GetMethodBody();
        if (body is null)
        {
            return;
        }

        foreach (var local in body.LocalVariables)
        {
            add(local.LocalType, $"a local variable in {name}");
        }

        foreach (var clause in body.ExceptionHandlingClauses)
        {
            if (clause.Flags == ExceptionHandlingClauseOptions.Clause)
            {
                add(clause.CatchType, $"a catch clause in {name}");
            }
        }

        var typeArguments = type.IsGenericType ? type.GetGenericArguments() : null;
        var methodArguments = method.IsGenericMethod ? method.GetGenericArguments() : null;
        foreach (var token in MemberTokens(body.GetILAsByteArray() ?? [], name))
        {
            switch (type.Module.ResolveMember(token, typeArguments, methodArguments))
            {
                case Type used:
                    add(used, $"the body of {name}");
                    break;
                case MethodBase called:
                    add(called.DeclaringType, $"the body of {name}, which calls {called.Name}");
                    if (called is MethodInfo calledInfo)
                    {
                        add(calledInfo.ReturnType, $"the body of {name}, through what {called.Name} returns");
                        foreach (var argument in calledInfo.IsGenericMethod ? calledInfo.GetGenericArguments() : [])
                        {
                            add(argument, $"the body of {name}, as a type argument of {called.Name}");
                        }
                    }

                    foreach (var parameter in called.GetParameters())
                    {
                        add(parameter.ParameterType, $"the body of {name}, through a parameter of {called.Name}");
                    }

                    break;
                case FieldInfo field:
                    add(field.DeclaringType, $"the body of {name}, which uses field {field.Name}");
                    add(field.FieldType, $"the body of {name}, through the type of field {field.Name}");
                    break;
                case var other:
                    throw new InvalidOperationException($"{type}.{name} names a member reflection cannot read: {other}.");
            }
        }
    }

    // The metadata tokens of the types, methods and fields the instructions
    // name, in order. Any other operand is stepped over by its size.
    private static IEnumerable<int> MemberTokens(byte[] il, string methodName)
    {
        var position = 0;
        while (position < il.Length)
        {
            var first = il[position++];
            var opCode = (first == 0xFE ? TwoByteOpCodes[il[position++]] : OneByteOpCodes[first])
                ?? throw new InvalidOperationException($"{methodName} holds an unknown opcode at byte {position - 1}.");

            switch (opCode.OperandType)
            {
                case OperandType.InlineNone:
                    break;
                case OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar:
                    position += 1;
                    break;
                case OperandType.InlineVar:
                    position += 2;
                    break;
                case OperandType.InlineBrTarget or OperandType.InlineI or OperandType.InlineSig
                    or OperandType.InlineString or OperandType.ShortInlineR:
                    position += 4;
                    break;
                case OperandType.InlineI8 or OperandType.InlineR:
                    position += 8;
                    break;
                case OperandType.InlineSwitch:
                    position += 4 + (4 * BitConverter.ToInt32(il, position));
                    break;
                case OperandType.InlineField or OperandType.InlineMethod or OperandType.InlineTok or OperandType.InlineType:
                    yield return BitConverter.ToInt32(il, position);
                    position += 4;
                    break;
                default:
                    throw new InvalidOperationException($"{methodName} holds an operand of a kind this does not read: {opCode.OperandType}.");
            }
        }
    }

    private static void AddConstraints(Type[] parameters, string where, Action<Type?, string> add)
    {
        foreach (var parameter in parameters)
        {
            foreach (var constraint in parameter.GetGenericParameterConstraints())
            {
                add(constraint, where);
            }
        }
    }

    // An attribute's own type, and any type passed to it, as in
    // [JsonConverter(typeof(SomeConverter))].
    private static void AddAttributes(IEnumerable<CustomAttributeData> attributes, string where, Action<Type?, string> add)
    {
        foreach (var attribute in attributes)
        {
            add(attribute.AttributeType, where);
            foreach (var argument in attribute.ConstructorArguments.Concat(attribute.NamedArguments.Select(named => named.TypedValue)))
            {
                // The argument's own type, such as an enum passed to a
                // parameter of type object, and a type passed as its value.
                add(argument.ArgumentType, where);
                foreach (var value in argument.Value is IEnumerable<CustomAttributeTypedArgument> values ? values : [argument])
                {
                    add(value.ArgumentType, where);
                    add(value.Value as Type, where);
                }
            }
        }
    }

    // The types a type is built from: an array's element type, a generic
    // type's definition and its arguments, and so on down. A generic
    // parameter is left out, since its namespace is that of the type that
    // declares it, which says nothing about what it stands for.
    private static IEnumerable<Type> Parts(Type? type)
    {
        if (type is null || type.IsGenericParameter)
        {
            return [];
        }

        if (type.HasElementType)
        {
            return Parts(type.GetElementType());
        }

        if (type.IsFunctionPointer)
        {
            return type.GetFunctionPointerParameterTypes().Append(type.GetFunctionPointerReturnType()).SelectMany(Parts);
        }

        if (type.IsConstructedGenericType)
        {
            return type.GetGenericArguments().SelectMany(Parts).Prepend(type.GetGenericTypeDefinition());
        }

        return [type];
    }
}
