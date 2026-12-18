using System;
using System.Collections.Generic;
using TanitakaTech.NestedDIContainer.Runtime;

namespace CrossAssembly;

public class ExternalBase
{
    [Inject] protected Uri Shared;
    [Inject] private Exception _ignored = null;
#if USE_INJECT_OPTIONAL
    [InjectOptional] protected Version OptionalField = new(4, 2);
    [InjectOptional] protected Version OptionalProperty { set => Calls.Add($"base optional {value}"); }
#endif

    public List<string> Calls { get; } = new();
    public Uri BaseValue => Shared;
    public Exception Ignored => _ignored;

    [Inject] protected string BaseSetter
    {
        set => Calls.Add($"base required {value} {BaseValue != null}");
    }
}
