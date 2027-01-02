using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace NextGenSoftware.OASIS.Tests.ServerSigning
{
    /// <summary>
    /// Follows the compiled calls of a method through the OASIS assemblies until one reaches a provider method that
    /// signs a chain transaction, which this node's key pays for when the caller supplies none. Interface and virtual
    /// calls follow every implementation in those assemblies; async, iterator and lambda bodies are followed too.
    /// </summary>
    internal sealed class ServerSigningCallGraph
    {
        private static readonly Regex SigningName = new(
            "^(Mint|Burn|Send(?!Email|Verification|Notification|Message|Chat)|Lock(?!Avatar)|Unlock(?!Avatar)|Withdraw|SetCollectionSize|CreateCollection|UpdateCollection|DeployContract|CallContract)\\w*(NFT|Nft|Token|Transaction|Collection|Contract|Async|Funds)?",
            RegexOptions.Compiled);

        private static readonly Dictionary<short, OpCode> Codes = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Select(f => (OpCode)f.GetValue(null)).ToDictionary(c => c.Value);

        private readonly HashSet<Assembly> _walked;
        private readonly Type[] _types;
        private readonly Dictionary<MethodBase, MethodBase[]> _calls = new();
        private readonly Dictionary<MethodBase, MethodBase[]> _targets = new();

        public ServerSigningCallGraph(params Assembly[] walked)
        {
            _walked = walked.ToHashSet();
            _types = walked.SelectMany(LoadableTypes).ToArray();
        }

        private static IEnumerable<Type> LoadableTypes(Assembly assembly)
        {
            try { return assembly.GetTypes(); }
            catch (ReflectionTypeLoadException ex) { return ex.Types.Where(t => t != null); }
        }

        /// <summary>The chain from <paramref name="entry"/> to the first signing method it reaches, or null.</summary>
        public string PathToSigning(MethodBase entry)
        {
            var from = new Dictionary<MethodBase, MethodBase> { [entry] = null };
            var queue = new Queue<MethodBase>();
            queue.Enqueue(entry);
            while (queue.Count > 0)
            {
                var method = queue.Dequeue();
                foreach (var called in Calls(method))
                {
                    if (IsSigningSink(called))
                    {
                        var path = new List<string> { Name(called) };
                        for (var step = method; step != null; step = from[step])
                            path.Add(Name(step));
                        path.Reverse();
                        return string.Join(" > ", path);
                    }
                    foreach (var target in Targets(called))
                        if (from.TryAdd(target, method))
                            queue.Enqueue(target);
                }
            }
            return null;
        }

        /// <summary>Whether any call reached from <paramref name="entry"/> through the walked assemblies matches.</summary>
        public bool Reaches(MethodBase entry, Func<MethodBase, bool> matches)
        {
            var seen = new HashSet<MethodBase> { entry };
            var queue = new Queue<MethodBase>();
            queue.Enqueue(entry);
            while (queue.Count > 0)
                foreach (var called in Calls(queue.Dequeue()))
                {
                    if (matches(called))
                        return true;
                    foreach (var target in Targets(called))
                        if (seen.Add(target))
                            queue.Enqueue(target);
                }
            return false;
        }

        private static string Name(MethodBase m) => $"{m.DeclaringType?.Name}.{m.Name}";

        private static bool IsSigningSink(MethodBase method)
        {
            var type = method.DeclaringType;
            if (type == null || !SigningName.IsMatch(method.Name)) return false;
            if (type.IsInterface)
                return type.Name is "IOASISNFTProvider" or "IOASISBlockchainStorageProvider" or "IOASISBridge" or "ISolanaService";
            return type.Namespace?.StartsWith("NextGenSoftware.OASIS.API.Providers.", StringComparison.Ordinal) == true
                && type.Name.EndsWith("OASIS", StringComparison.Ordinal);
        }

        private MethodBase[] Targets(MethodBase called)
        {
            if (_targets.TryGetValue(called, out var known)) return known;
            var found = new List<MethodBase>();
            var type = called.DeclaringType;
            if (type != null && _walked.Contains(type.Assembly))
            {
                if (!called.IsAbstract) found.Add(called);
                if (called is MethodInfo info && info.IsVirtual)
                {
                    if (type.IsInterface)
                        foreach (var implementer in _types.Where(t => t.IsClass && !t.IsAbstract && type.IsAssignableFrom(t)))
                        {
                            var map = implementer.GetInterfaceMap(type);
                            var index = Array.FindIndex(map.InterfaceMethods, m => m.MetadataToken == info.MetadataToken);
                            if (index >= 0 && map.TargetMethods[index] != null) found.Add(map.TargetMethods[index]);
                        }
                    else
                        foreach (var derived in _types.Where(t => t.IsSubclassOf(type)))
                            found.AddRange(derived.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                                .Where(m => m.IsVirtual && m.GetBaseDefinition().MetadataToken == info.GetBaseDefinition().MetadataToken
                                    && m.GetBaseDefinition().Module == info.GetBaseDefinition().Module));
                }
            }
            return _targets[called] = found.ToArray();
        }

        private MethodBase[] Calls(MethodBase method)
        {
            if (_calls.TryGetValue(method, out var known)) return known;
            var found = new List<MethodBase>();
            var machine = method.GetCustomAttribute<AsyncStateMachineAttribute>()?.StateMachineType
                ?? method.GetCustomAttribute<IteratorStateMachineAttribute>()?.StateMachineType;
            if (machine != null)
            {
                // The state machine takes the class's type parameters and then the method's.
                var arguments = (method.DeclaringType?.IsGenericType == true ? method.DeclaringType.GetGenericArguments() : Type.EmptyTypes)
                    .Concat(method.IsGenericMethod ? method.GetGenericArguments() : Type.EmptyTypes).ToArray();
                if (machine.IsGenericTypeDefinition && machine.GetGenericArguments().Length == arguments.Length)
                    machine = machine.MakeGenericType(arguments);
                var next = machine.GetMethod("MoveNext", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (next != null) found.AddRange(Calls(next));
            }

            var il = method.GetMethodBody()?.GetILAsByteArray();
            if (il != null)
            {
                var typeArguments = method.DeclaringType?.IsGenericType == true ? method.DeclaringType.GetGenericArguments() : null;
                var methodArguments = method.IsGenericMethod ? method.GetGenericArguments() : null;
                for (var i = 0; i < il.Length;)
                {
                    short value = il[i++];
                    if (value == 0xFE) value = unchecked((short)(0xFE00 | il[i++]));
                    var code = Codes[value];
                    if (code.OperandType == OperandType.InlineMethod)
                        found.Add(method.Module.ResolveMethod(BitConverter.ToInt32(il, i), typeArguments, methodArguments));
                    i += code.OperandType switch
                    {
                        OperandType.InlineNone => 0,
                        OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                        OperandType.InlineVar => 2,
                        OperandType.InlineI8 or OperandType.InlineR => 8,
                        OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32(il, i),
                        _ => 4
                    };
                }
            }
            return _calls[method] = found.ToArray();
        }
    }
}
