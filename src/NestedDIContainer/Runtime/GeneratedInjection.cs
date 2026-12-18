using System;
using System.ComponentModel;

namespace TanitakaTech.NestedDIContainer.Runtime
{
    /// <summary>Opts a partial class into compile-time member injection when the generator supports it.</summary>
    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    public sealed class GenerateInjectionAttribute : Attribute { }

    /// <summary>Dispatch contract for generated code. A false result leaves the target untouched.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public interface IGeneratedInjection
    {
        bool TryInject(ScopeContainer scope, Type runtimeType);
    }

    /// <summary>Typed assignment for supported members in the container's ordered reflection plan.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public interface IGeneratedMemberInjection
    {
        bool TryInjectMember(ScopeContainer scope, Type runtimeType, Type declaringType, string name, bool isProperty, bool optional);
    }

    /// <summary>Typed resolution with the argument checks used by reflection member assignment.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static class GeneratedDependency
    {
        public static T ResolveRequired<T>(ScopeContainer scope) where T : class
        {
            return Cast<T>(scope.Resolve(typeof(T)));
        }

        public static T ResolveOptional<T>(ScopeContainer scope) where T : class
        {
            return Cast<T>(scope.TryResolve(typeof(T)));
        }

        private static T Cast<T>(object value) where T : class
        {
            try
            {
                return (T)value;
            }
            catch (InvalidCastException)
            {
                throw new ArgumentException($"Object of type '{value.GetType()}' cannot be converted to type '{typeof(T)}'.");
            }
        }
    }
}
