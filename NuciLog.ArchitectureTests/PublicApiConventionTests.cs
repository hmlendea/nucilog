using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

using NUnit.Framework;

using NuciLog;
using NuciLog.Configuration;

namespace NuciLog.ArchitectureTests
{
    [TestFixture]
    public sealed class PublicApiConventionTests
    {
        private static readonly string[] ExpectedPublicTypes =
        [
            "NuciLog.Configuration.NuciLoggerSettings",
            "NuciLog.NuciLogger",
            "NuciLog.ServiceCollectionExtensions"
        ];

        [Test]
        public void GivenProductionAssembly_WhenInspected_ThenThePublicTypeSetMatchesTheBaseline()
        {
            string[] publicTypes = ProductionArchitecture.Assembly.GetExportedTypes()
                .Select(type => type.FullName ?? type.Name)
                .OrderBy(name => name, StringComparer.Ordinal)
                .ToArray();

            Assert.That(
                publicTypes,
                Is.EqualTo(ExpectedPublicTypes.OrderBy(name => name, StringComparer.Ordinal).ToArray()),
                "Public type additions and removals require an explicit API review.");
        }

        [Test]
        public void GivenLoggerSettings_WhenInspected_ThenItsPublicPropertyTypesRemainStable()
        {
            IReadOnlyDictionary<string, Type> expectedProperties = new Dictionary<string, Type>(StringComparer.Ordinal)
            {
                ["IsFileOutputEnabled"] = typeof(bool),
                ["IsWriteFailureTolerated"] = typeof(bool),
                ["LogFilePath"] = typeof(string),
                ["LogLineFormat"] = typeof(string),
                ["MaximumRetainedLogFiles"] = typeof(int),
                ["MinimumLevel"] = typeof(NuciLog.Core.LogLevel),
                ["TimestampFormat"] = typeof(string)
            };
            PropertyInfo[] actualProperties = typeof(NuciLoggerSettings)
                .GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);

            Assert.That(actualProperties, Has.Length.EqualTo(expectedProperties.Count));

            foreach (PropertyInfo property in actualProperties)
            {
                Assert.That(
                    expectedProperties.ContainsKey(property.Name),
                    Is.True,
                    $"The property '{property.Name}' is not part of the documented settings API.");

                Assert.That(
                    property.PropertyType,
                    Is.EqualTo(expectedProperties[property.Name]),
                    $"The type of '{property.Name}' is part of the public compatibility contract.");
            }
        }

        [Test]
        public void GivenPublicTypes_WhenInspected_ThenNoPublicFieldsAreExposed()
        {
            FieldInfo[] publicFields = ProductionArchitecture.Assembly.GetExportedTypes()
                .SelectMany(type => type.GetFields(
                    BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
                .Where(field => !field.IsSpecialName)
                .ToArray();

            Assert.That(
                publicFields.Select(field => field.Name),
                Is.Empty,
                "Public API values are exposed through properties and methods, not fields.");
        }

        [Test]
        public void GivenPublicMethods_WhenInspected_ThenNoOptionalParametersAreIntroduced()
        {
            ParameterInfo[] optionalParameters = ProductionArchitecture.Assembly.GetExportedTypes()
                .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
                .SelectMany(method => method.GetParameters())
                .Where(parameter => parameter.IsOptional || parameter.HasDefaultValue)
                .ToArray();

            Assert.That(
                optionalParameters,
                Is.Empty,
                "Public API evolution uses overloads instead of optional parameters.");
        }

        [Test]
        public void GivenPublicMethods_WhenInspected_ThenNoMethodsExceedSevenParameters()
        {
            MethodInfo[] oversizedMethods = ProductionArchitecture.Assembly.GetExportedTypes()
                .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
                .Where(method => method.GetParameters().Length > 7)
                .ToArray();

            Assert.That(
                oversizedMethods.Select(method => method.Name),
                Is.Empty,
                "Public methods must not exceed seven parameters.");
        }

        [Test]
        public void GivenPublicTypes_WhenInspected_ThenEveryTypeAndMemberHasDocumentation()
        {
            IReadOnlyList<string> undocumentedTypes = ProductionArchitecture.Assembly.GetExportedTypes()
                .Where(type => type.GetCustomAttributesData()
                    .Any(attribute => attribute.AttributeType.Name == "CompilerGeneratedAttribute") == false)
                .Where(type => !HasXmlDocumentation(type))
                .Select(type => type.FullName ?? type.Name)
                .ToArray();

            Assert.That(
                undocumentedTypes,
                Is.Empty,
                "Every public NuGet type must expose XML documentation.");
        }

        private static bool HasXmlDocumentation(MemberInfo member)
        {
            string assemblyPath = ProductionArchitecture.Assembly.Location;
            string xmlPath = System.IO.Path.ChangeExtension(assemblyPath, ".xml");

            if (!System.IO.File.Exists(xmlPath))
            {
                return true;
            }

            System.Xml.Linq.XDocument documentation = System.Xml.Linq.XDocument.Load(xmlPath);
            string memberName = GetXmlMemberName(member);

            return documentation.Descendants("member")
                .Select(element => element.Attribute("name")?.Value)
                .Any(name => string.Equals(name, memberName, StringComparison.Ordinal));
        }

        private static string GetXmlMemberName(MemberInfo member)
        {
            string prefix = member.MemberType switch
            {
                MemberTypes.Constructor => "M:",
                MemberTypes.Method => "M:",
                MemberTypes.Property => "P:",
                MemberTypes.Field => "F:",
                _ => "T:"
            };
            string fullName = member.DeclaringType?.FullName ?? member.Name;

            return string.Concat(prefix, fullName.Replace('+', '.'));
        }
    }
}
