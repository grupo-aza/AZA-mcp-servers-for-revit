using RevitMCPCommandSet.Utils;
using Xunit;

namespace AZAMCP.UnitTests
{
    // .NET's own types stand in for the Revit API, which can't be loaded outside Revit.
    public class ApiLookupTests
    {
        private readonly ApiLookup _lookup = new ApiLookup(new[] { typeof(string).Assembly, typeof(ApiLookupTests).Assembly });

        public class Base
        {
            public string Inherited => "";
        }

        public class Sample : Base
        {
            public static Sample Create(int count, out string error)
            {
                error = null;
                return new Sample();
            }

            [Obsolete("Use Create instead.")]
            public void Old() { }

            public double Width { get; private set; }

            public enum Mode { First, Second }
        }

        [Fact]
        public void ListsAMethodsExactSignature()
        {
            var type = Assert.Single(_lookup.Find("Sample.Create", null, 50).Types);
            Assert.Equal("static Sample Create(Int32 count, out String error)", Assert.Single(type.Members).Signature);
        }

        [Fact]
        public void ShowsObsoleteMembersAndReadOnlyProperties()
        {
            var type = Assert.Single(_lookup.Find("Sample", null, 50).Types);
            Assert.Equal("Use Create instead.", type.Members.Single(m => m.Signature.Contains("Old")).Obsolete);
            Assert.Contains(type.Members, m => m.Signature == "Double Width { get; }");
            Assert.DoesNotContain(type.Members, m => m.Signature.Contains("get_Width"));
            Assert.DoesNotContain(type.Members, m => m.Signature.Contains("Inherited"));
        }

        [Fact]
        public void FindsInheritedMembersAndSaysWhereTheyComeFrom()
        {
            var type = Assert.Single(_lookup.Find("sample.inherited", null, 50).Types);
            Assert.EndsWith("Base", Assert.Single(type.Members).DeclaredIn);
        }

        [Fact]
        public void ListsEnumValues()
        {
            var type = Assert.Single(_lookup.Find("Sample.Mode", null, 50).Types);
            Assert.Equal(new[] { "First", "Second" }, type.Members.Select(m => m.Signature));
        }

        [Fact]
        public void FindsAMemberByItsNameAlone()
        {
            Assert.Contains(_lookup.Find("Inherited", null, 50).Types, t => t.Name.EndsWith("Base"));
        }

        [Fact]
        public void SuggestsSimilarNamesWhenNothingMatches()
        {
            var missingMember = _lookup.Find("Sample.CreateNew", null, 50);
            Assert.False(missingMember.Found);
            Assert.Contains("Create", missingMember.Suggestions);

            var missingType = _lookup.Find("StringBuild", null, 50);
            Assert.False(missingType.Found);
            Assert.Contains("System.Text.StringBuilder", missingType.Suggestions);
        }

        [Fact]
        public void LimitsAndFiltersMembers()
        {
            var limited = Assert.Single(_lookup.Find("System.String", null, 5).Types);
            Assert.True(limited.Truncated);
            Assert.Equal(5, limited.Members.Count);

            var filtered = Assert.Single(_lookup.Find("System.String", "IndexOf", 100).Types);
            Assert.All(filtered.Members, m => Assert.Contains("IndexOf", m.Signature));
        }

        [Fact]
        public void RequiresAQuery()
        {
            Assert.Throws<ArgumentException>(() => _lookup.Find(" ", null, 50));
        }
    }
}
