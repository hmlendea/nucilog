using System;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;

using NUnit.Framework;

using NuciLog;
using NuciLog.Configuration;

namespace NuciLog.ArchitectureTests
{
    [TestFixture]
    public sealed class CompiledContractTests
    {
        private static Assembly ProductionAssembly => ProductionArchitecture.Assembly;

        [Test]
        public void GivenProductionAssembly_WhenLoaded_ThenEveryPublicTypeIsSealedOrStatic()
        {
            Type[] offenders = ProductionAssembly.GetTypes()
                .Where(type => type.IsPublic && type.Namespace is not null &&
                    type.Namespace.StartsWith("NuciLog", StringComparison.Ordinal))
                .Where(type => type.IsClass && !type.IsAbstract && !type.IsSealed)
                .ToArray();

            Assert.That(
                offenders.Select(type => type.FullName),
                Is.Empty,
                "Every public production class must be sealed or static.");
        }

        [Test]
        public void GivenProductionAssembly_WhenLoaded_ThenEveryPublicTypeResidesInTheRootOrConfigurationNamespace()
        {
            Type[] offenders = ProductionAssembly.GetTypes()
                .Where(type => type.IsPublic)
                .Where(type => type.Namespace is not null)
                .Where(type => type.Namespace != "NuciLog" && type.Namespace != "NuciLog.Configuration")
                .ToArray();

            Assert.That(
                offenders.Select(type => type.FullName),
                Is.Empty,
                "Public types must reside in the documented root or configuration namespace.");
        }

        [Test]
        public void GivenSettingsModel_WhenInspected_ThenItsPropertiesArePublicAutoProperties()
        {
            PropertyInfo[] properties = typeof(NuciLoggerSettings)
                .GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);

            Assert.That(properties, Is.Not.Empty, "The settings model must expose configuration properties.");

            foreach (PropertyInfo property in properties)
            {
                Assert.That(property.GetMethod, Is.Not.Null, $"{property.Name} must declare a getter.");
                Assert.That(property.SetMethod, Is.Not.Null, $"{property.Name} must declare a setter.");
                Assert.That(property.GetIndexParameters(), Is.Empty, $"{property.Name} must not be an indexer.");
                Assert.That(
                    property.PropertyType.IsNested || property.PropertyType.IsPublic ||
                        property.PropertyType.IsPrimitive || property.PropertyType == typeof(string),
                    Is.True,
                    $"{property.Name} must use a public, primitive, or string type.");
            }
        }

        [Test]
        public void GivenLogger_WhenInspected_ThenItDoesNotExposePublicConstructorsWithManyParameters()
        {
            ConstructorInfo[] constructors = typeof(NuciLogger)
                .GetConstructors(BindingFlags.Public | BindingFlags.Instance);

            Assert.That(constructors, Is.Not.Empty, "The logger must declare a public constructor.");

            foreach (ConstructorInfo constructor in constructors)
            {
                Assert.That(
                    constructor.GetParameters().Length,
                    Is.LessThanOrEqualTo(7),
                    "Constructors must not exceed seven parameters.");
            }
        }

        [Test]
        public void GivenLogger_WhenInspected_ThenItDeclaresNoPublicStaticMutableState()
        {
            FieldInfo[] mutableStatics = typeof(NuciLogger)
                .GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
                .Where(field => !field.IsInitOnly && !field.IsLiteral)
                .ToArray();

            Assert.That(
                mutableStatics.Select(field => field.Name),
                Is.Empty,
                "The logger must not expose public mutable static state.");
        }

        [Test]
        public void GivenServiceCollectionExtensions_WhenInspected_ThenItIsStaticSealedAndAbstract()
        {
            Type extensions = typeof(ServiceCollectionExtensions);

            Assert.That(extensions.IsAbstract, Is.True, "The extensions class must be static.");
            Assert.That(extensions.IsSealed, Is.True, "A static class is sealed by the compiler.");
            Assert.That(extensions.IsClass, Is.True, "The extensions class must be a class.");
        }

        [Test]
        public void GivenServiceCollectionExtensions_WhenInspected_ThenItsRegistrationMethodsAreExtensionMethods()
        {
            MethodInfo[] methods = typeof(ServiceCollectionExtensions)
                .GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly);

            Assert.That(methods, Is.Not.Empty, "The extensions class must declare registration methods.");

            foreach (MethodInfo method in methods)
            {
                ParameterInfo? first = method.GetParameters().FirstOrDefault();

                Assert.That(
                    method.GetCustomAttribute<ExtensionAttribute>(),
                    Is.Not.Null,
                    $"The registration method '{method.Name}' must be an extension method.");

                Assert.That(first, Is.Not.Null, $"The registration method '{method.Name}' must declare its receiver.");

                Assert.That(
                    method.ReturnType,
                    Is.EqualTo(first!.ParameterType),
                    $"The registration method '{method.Name}' must return the extended collection for chaining.");
            }
        }

        [Test]
        public void GivenProductionAssembly_WhenInspected_ThenNoTypeDeclaresAFinaliser()
        {
            Type[] finalisableTypes = ProductionAssembly.GetTypes()
                .Where(type => type.GetMethod("Finalize", BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly) is not null)
                .ToArray();

            Assert.That(
                finalisableTypes.Select(type => type.FullName),
                Is.Empty,
                "Production types must not declare finalisers.");
        }

        [Test]
        public void GivenProductionAssembly_WhenInspected_ThenNoTypeDeclaresAStaticConstructorWithSideEffects()
        {
            Type[] staticConstructors = ProductionAssembly.GetTypes()
                    .Where(type => type.TypeInitializer is not null)
                    .Where(type => !type.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false))
                    .ToArray();
            Assert.That(
                staticConstructors.Select(type => type.FullName),
                Is.Empty,
                "Static initialisers must be avoided in favour of explicit initialisation.");
        }
    }
}
