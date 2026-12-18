#pragma warning disable CS0649 // Reflection writes the test fixture fields.
using System;
using System.Diagnostics;
using System.Reflection;
using CrossAssembly;
using System.Linq;
using TanitakaTech.NestedDIContainer;
using TanitakaTech.NestedDIContainer.Runtime;

var scope = new ScopeContainer(null, null);
scope.Bind(typeof(string), "required");
scope.Bind(typeof(Uri), new Uri("https://example.org/"));

if (args.Length > 0 && args[0] == "benchmark")
{
    object target = args[1] == "generated" ? new GeneratedTarget() : new ReflectionTarget();
    var firstBytes = GC.GetAllocatedBytesForCurrentThread();
    var firstStart = Stopwatch.GetTimestamp();
    scope.Inject(target);
    var firstElapsed = Stopwatch.GetTimestamp() - firstStart;
    firstBytes = GC.GetAllocatedBytesForCurrentThread() - firstBytes;
    var times = new double[15];
    var bytes = new double[15];
    const int operations = 100_000;
    for (var batch = -1; batch < times.Length; batch++)
    {
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var start = Stopwatch.GetTimestamp();
        for (var operation = 0; operation < operations; operation++)
        {
            scope.Inject(target);
        }

        if (batch >= 0)
        {
            times[batch] = (Stopwatch.GetTimestamp() - start) * 1e9 / Stopwatch.Frequency / operations;
            bytes[batch] = (GC.GetAllocatedBytesForCurrentThread() - allocated) / (double)operations;
        }
    }

    Array.Sort(times);
    Array.Sort(bytes);
    Console.WriteLine($"{firstElapsed * 1e6 / Stopwatch.Frequency:F2}\t{firstBytes}\t{times[7]:F2}\t{times[13]:F2}\t{bytes[7]:F2}");
    return;
}

var generated = new Generated();
VerifyGenerated(generated);
scope.Inject(generated);
Check(generated.Calls == 1, "One setter call per Inject");
scope.Inject(generated);
Check(generated.Calls == 2, "Explicit reinjection");
Check(generated.Order == "ABAB", "Properties keep declaration order");
#if USE_INJECT_OPTIONAL
Check(generated.Optional == null, "Missing optional fields overwrite existing values");
var optionalScope = new ScopeContainer(null, scope);
optionalScope.Bind(typeof(Version), new Version(1, 2));
optionalScope.Inject(generated);
Check(generated.Optional.Equals(new Version(1, 2)), "Optional dependency is injected");
#endif

var derived = new Derived();
scope.Inject(derived);
Check(derived.Child == "required" && derived.Calls == 1, "Derived runtime type uses the complete reflection path");
var unsupported = new Unsupported();
Check((object)unsupported is not IGeneratedInjection, "Value-type member disables generation for the whole target");
var values = new ScopeContainer(null, scope);
values.Bind(typeof(int), 42);
values.Inject(unsupported);
Check(unsupported.Number == 42 && unsupported.Text == "required", "Unsupported type retains reflection");

var inherited = new InheritsInjection();
Check((object)inherited is not IGeneratedInjection, "Inherited injection uses the ordered member plan");
VerifyGeneratedMembers(inherited);
scope.Inject(inherited);
Check(inherited.Inherited == "required" && inherited.Local == "required", "Inherited injection retains both members");

var backing = new BackingField();
Check((object)backing is not IGeneratedInjection, "Backing field prevents generation");
scope.Inject(backing);
Check(backing.Text == "required", "Backing field retains reflection");

var error = new Throwing();
VerifyGenerated(error);
Throws<TargetInvocationException>(() => scope.Inject(error), e => e.InnerException is InvalidOperationException);
Check(error.Calls == 1, "A failed setter is invoked once");
Throws<ConstructException>(() => new ScopeContainer(null, null).Inject(error));
Check(error.Calls == 1, "Missing required dependency fails before invoking setter");
var wrongType = new ScopeContainer(null, scope);
wrongType.Bind(typeof(string), new object());
Throws<ArgumentException>(() => wrongType.Inject(error));
Check(error.Calls == 1, "Wrong type fails before invoking setter");

var hybrid = new CrossAssemblyGenerated();
var reflection = new CrossAssemblyReflection();
VerifyGeneratedMembers(hybrid);
scope.Inject(hybrid);
scope.Inject(reflection);
Check(hybrid.Value == reflection.Value && hybrid.BaseValue == reflection.BaseValue && hybrid.BaseValue != null,
    "Hidden fields of different declaring types are assigned separately");
Check(hybrid.Ignored == null && reflection.Ignored == null, "Private base fields remain unassigned");
Check(hybrid.Calls.SequenceEqual(reflection.Calls) && hybrid.Calls.Count >= 2,
    "Cross-assembly setters match reflection ordering and execute once");
scope.Inject(hybrid);
Check(hybrid.Calls.SequenceEqual(reflection.Calls.Concat(reflection.Calls)),
    "A second explicit injection reuses the plan without duplicating setters");
var unknownDerived = new CrossAssemblyUnmarkedDerived();
scope.Inject(unknownDerived);
Check(unknownDerived.Local != null && unknownDerived.Value == null && unknownDerived.BaseValue != null,
    "Unmarked derived target remains reflection-only");
var hybridThrowing = new CrossAssemblyThrowing();
Throws<TargetInvocationException>(() => scope.Inject(hybridThrowing), e => e.InnerException is InvalidOperationException);
Check(hybridThrowing.Errors == 1, "Cross-assembly throwing setter is not repeated");

Console.WriteLine("Injection regression checks passed.");

static void VerifyGeneratedMembers(object target)
{
#if EXPECT_GENERATOR
    Check(target is IGeneratedMemberInjection, "Generator emits the ordered member contract");
#else
    Check(target is not IGeneratedMemberInjection, "Ordered member plan falls back without the generator");
#endif
}

static void VerifyGenerated(object target)
{
#if EXPECT_GENERATOR
    Check(target is IGeneratedInjection, "Generator emits runtime contract");
#else
    Check(target is not IGeneratedInjection, "Marker compiles and falls back without the generator");
#endif
}

static void Check(bool result, string message)
{
    if (!result)
    {
        throw new Exception(message);
    }
}

static void Throws<T>(Action action, Func<T, bool> predicate = null) where T : Exception
{
    try
    {
        action();
    }
    catch (T error) when (predicate == null || predicate(error))
    {
        return;
    }

    throw new Exception($"Expected {typeof(T).Name}");
}

[GenerateInjection]
partial class Generated
{
    [Inject] private string _text;
    [Inject] private Uri _uri;
#if USE_INJECT_OPTIONAL
    [InjectOptional] private Version _optional = new Version(9, 9);
    public Version Optional => _optional;
    [InjectOptional] private Version OptionalValue
    {
        set
        {
            if (Order.Length != Calls * 2)
                throw new Exception("Optional property must run after required properties");
        }
    }
#endif

    public int Calls { get; private set; }
    public string Order { get; private set; } = "";
    [Inject] protected string First
    {
        set
        {
            if (value != "required" || (GetType() == typeof(Generated) && (_text != value || _uri == null)))
                throw new Exception("Fields must be injected before properties");
            Calls++;
            Order += "A";
        }
    }

    [Inject] protected string Second { set => Order += "B"; }
}

class Derived : Generated
{
    [Inject] public string Child { get; private set; }
}

[GenerateInjection]
partial class Unsupported
{
    [Inject] public int Number { get; private set; }
    [Inject] public string Text { get; private set; }
}

class Base
{
    [Inject] public string Inherited { get; protected set; }
}

[GenerateInjection]
partial class InheritsInjection : Base
{
    [Inject] public string Local { get; private set; }
}

[GenerateInjection]
partial class BackingField
{
    [field: Inject] public string Text { get; private set; }
    [Inject] public Uri Uri { get; private set; }
}

[GenerateInjection]
partial class Throwing
{
    public int Calls { get; private set; }
    [Inject] private string Setter
    {
        set
        {
            Calls++;
            throw new InvalidOperationException();
        }
    }
}

[GenerateInjection]
partial class GeneratedTarget
{
    [Inject] private string _text;
    [Inject] private Uri _uri;
    public bool IsInjected => _text != null && _uri != null;
}

class ReflectionTarget
{
    [Inject] private string _text;
    [Inject] private Uri _uri;
    public bool IsInjected => _text != null && _uri != null;
}

[GenerateInjection]
partial class CrossAssemblyGenerated : ExternalBase
{
    [Inject] private new string Shared;
    public string Value => Shared;
    [Inject] private string Setter { set => Calls.Add($"derived required {value} {Shared != null}"); }
#if USE_INJECT_OPTIONAL
    [InjectOptional] private Version OptionalLocal { set => Calls.Add($"derived optional {value} {OptionalField == null}"); }
#endif
}

class CrossAssemblyReflection : ExternalBase
{
    [Inject] private new string Shared;
    public string Value => Shared;
    [Inject] private string Setter { set => Calls.Add($"derived required {value} {Shared != null}"); }
#if USE_INJECT_OPTIONAL
    [InjectOptional] private Version OptionalLocal { set => Calls.Add($"derived optional {value} {OptionalField == null}"); }
#endif
}

class CrossAssemblyUnmarkedDerived : CrossAssemblyGenerated
{
    [Inject] public Uri Local { get; private set; }
}

[GenerateInjection]
partial class CrossAssemblyThrowing : ExternalBase
{
    public int Errors { get; private set; }
    [Inject] private string Setter
    {
        set
        {
            Errors++;
            throw new InvalidOperationException();
        }
    }
}
