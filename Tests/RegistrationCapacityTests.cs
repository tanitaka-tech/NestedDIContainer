using System;
using NUnit.Framework;

namespace TanitakaTech.NestedDIContainer.Tests
{
    public class RegistrationCapacityTests
    {
        private interface IFirst { }
        private interface ISecond { }
        private sealed class Service : IFirst, ISecond { }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(16)]
        public void BindingsKeepTheirScopeAndIdentity(int capacity)
        {
            var parent = new ScopeContainer(null, null, capacity);
            var shared = new Service();
            var binder = new DependencyBinder(parent, default);
            binder.Bind<Service, IFirst, ISecond>(shared);

            var child = new ScopeContainer(null, parent);
            var local = new Service();
            child.Bind(typeof(IFirst), local);

            Assert.AreSame(local, child.Resolve<IFirst>());
            Assert.AreSame(shared, parent.Resolve<IFirst>());
            Assert.AreSame(shared, child.Resolve<ISecond>());
            Assert.Throws<ConstructException>(() => parent.Bind(typeof(IFirst), local));
            Assert.AreSame(shared, parent.Resolve<IFirst>());
        }

        [Test]
        public void RejectsNegativeCapacity()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new ScopeContainer(null, null, -1));
        }
    }
}
