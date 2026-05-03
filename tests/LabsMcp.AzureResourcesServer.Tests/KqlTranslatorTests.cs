using LabsMcp.AzureResourcesServer.Models;
using LabsMcp.AzureResourcesServer.Translation;

namespace LabsMcp.AzureResourcesServer.Tests;

public class KqlTranslatorTests
{
    private const int MaxNodes = 30;

    // ── Single field filters ─────────────────────────────────────────────────

    [Fact]
    public void Field_Contains_Name_ProducesCorrectKql()
    {
        var filter = new FieldFilter { Field = "name", Operator = "contains", Value = "prod" };
        string? kql = KqlTranslator.Translate(filter, MaxNodes);
        Assert.Equal("name contains \"prod\"", kql);
    }

    [Fact]
    public void Field_Eq_Type_ProducesCorrectKql()
    {
        var filter = new FieldFilter { Field = "type", Operator = "eq", Value = "microsoft.compute/virtualmachines" };
        string? kql = KqlTranslator.Translate(filter, MaxNodes);
        Assert.Equal("type =~ \"microsoft.compute/virtualmachines\"", kql);
    }

    [Fact]
    public void Field_StartsWith_ResourceGroup_ProducesCorrectKql()
    {
        var filter = new FieldFilter { Field = "resourceGroup", Operator = "startsWith", Value = "rg-" };
        string? kql = KqlTranslator.Translate(filter, MaxNodes);
        Assert.Equal("resourceGroup startswith \"rg-\"", kql);
    }

    [Fact]
    public void Field_EndsWith_Location_ProducesCorrectKql()
    {
        var filter = new FieldFilter { Field = "location", Operator = "endsWith", Value = "europe" };
        string? kql = KqlTranslator.Translate(filter, MaxNodes);
        Assert.Equal("location endswith \"europe\"", kql);
    }

    // ── Case insensitivity for operator ─────────────────────────────────────

    [Fact]
    public void Field_Operator_IsCaseInsensitive()
    {
        var filter = new FieldFilter { Field = "name", Operator = "CONTAINS", Value = "test" };
        string? kql = KqlTranslator.Translate(filter, MaxNodes);
        Assert.Equal("name contains \"test\"", kql);
    }

    // ── Tag filters ──────────────────────────────────────────────────────────

    [Fact]
    public void Tag_KeyExists_ProducesCorrectKql()
    {
        var filter = new TagFilter { Key = "env", Value = null };
        string? kql = KqlTranslator.Translate(filter, MaxNodes);
        Assert.Equal("isnotnull(tags[\"env\"])", kql);
    }

    [Fact]
    public void Tag_Contains_ProducesCorrectKql()
    {
        var filter = new TagFilter { Key = "env", Value = "prod", Exact = false };
        string? kql = KqlTranslator.Translate(filter, MaxNodes);
        Assert.Equal("tags[\"env\"] contains \"prod\"", kql);
    }

    [Fact]
    public void Tag_Exact_Match_ProducesCorrectKql()
    {
        var filter = new TagFilter { Key = "environment", Value = "production", Exact = true };
        string? kql = KqlTranslator.Translate(filter, MaxNodes);
        Assert.Equal("tags[\"environment\"] =~ \"production\"", kql);
    }

    // ── TypeIn filter ────────────────────────────────────────────────────────

    [Fact]
    public void TypeIn_Single_ProducesCorrectKql()
    {
        var filter = new TypeInFilter { Types = ["microsoft.compute/virtualmachines"] };
        string? kql = KqlTranslator.Translate(filter, MaxNodes);
        Assert.Equal("type in~ (\"microsoft.compute/virtualmachines\")", kql);
    }

    [Fact]
    public void TypeIn_Multiple_ProducesCorrectKql()
    {
        var filter = new TypeInFilter
        {
            Types = ["microsoft.compute/virtualmachines", "microsoft.storage/storageaccounts"]
        };
        string? kql = KqlTranslator.Translate(filter, MaxNodes);
        Assert.Equal("type in~ (\"microsoft.compute/virtualmachines\", \"microsoft.storage/storageaccounts\")", kql);
    }

    // ── AND filter ───────────────────────────────────────────────────────────

    [Fact]
    public void And_TwoConditions_ProducesCorrectKql()
    {
        var filter = new AndFilter
        {
            Conditions =
            [
                new FieldFilter { Field = "name", Operator = "contains", Value = "web" },
                new FieldFilter { Field = "location", Operator = "eq", Value = "westeurope" }
            ]
        };
        string? kql = KqlTranslator.Translate(filter, MaxNodes);
        Assert.Equal("(name contains \"web\") and (location =~ \"westeurope\")", kql);
    }

    [Fact]
    public void And_SingleCondition_IsUnwrapped()
    {
        var filter = new AndFilter
        {
            Conditions = [new FieldFilter { Field = "name", Operator = "eq", Value = "myvm" }]
        };
        string? kql = KqlTranslator.Translate(filter, MaxNodes);
        Assert.Equal("name =~ \"myvm\"", kql);
    }

    // ── OR filter ────────────────────────────────────────────────────────────

    [Fact]
    public void Or_TwoConditions_ProducesCorrectKql()
    {
        var filter = new OrFilter
        {
            Conditions =
            [
                new FieldFilter { Field = "location", Operator = "eq", Value = "westeurope" },
                new FieldFilter { Field = "location", Operator = "eq", Value = "northeurope" }
            ]
        };
        string? kql = KqlTranslator.Translate(filter, MaxNodes);
        Assert.Equal("(location =~ \"westeurope\") or (location =~ \"northeurope\")", kql);
    }

    // ── NOT filter ───────────────────────────────────────────────────────────

    [Fact]
    public void Not_WrapsCondition_ProducesCorrectKql()
    {
        var filter = new NotFilter
        {
            Condition = new FieldFilter { Field = "type", Operator = "contains", Value = "preview" }
        };
        string? kql = KqlTranslator.Translate(filter, MaxNodes);
        Assert.Equal("not (type contains \"preview\")", kql);
    }

    // ── Nested boolean logic ─────────────────────────────────────────────────

    [Fact]
    public void AndOrNot_Nested_ProducesCorrectKql()
    {
        // (name contains "web") AND (NOT (type eq "microsoft.compute/disks"))
        var filter = new AndFilter
        {
            Conditions =
            [
                new FieldFilter { Field = "name", Operator = "contains", Value = "web" },
                new NotFilter
                {
                    Condition = new FieldFilter { Field = "type", Operator = "eq", Value = "microsoft.compute/disks" }
                }
            ]
        };
        string? kql = KqlTranslator.Translate(filter, MaxNodes);
        Assert.Equal(
            "(name contains \"web\") and (not (type =~ \"microsoft.compute/disks\"))",
            kql);
    }

    [Fact]
    public void Or_Nested_Inside_And_ProducesCorrectKql()
    {
        // (name contains "prod") AND ((location eq "westeurope") OR (location eq "northeurope"))
        var filter = new AndFilter
        {
            Conditions =
            [
                new FieldFilter { Field = "name", Operator = "contains", Value = "prod" },
                new OrFilter
                {
                    Conditions =
                    [
                        new FieldFilter { Field = "location", Operator = "eq", Value = "westeurope" },
                        new FieldFilter { Field = "location", Operator = "eq", Value = "northeurope" }
                    ]
                }
            ]
        };
        string? kql = KqlTranslator.Translate(filter, MaxNodes);
        Assert.Equal(
            "(name contains \"prod\") and ((location =~ \"westeurope\") or (location =~ \"northeurope\"))",
            kql);
    }

    // ── Null filter ──────────────────────────────────────────────────────────

    [Fact]
    public void Null_Filter_ReturnsNull()
    {
        string? kql = KqlTranslator.Translate(null, MaxNodes);
        Assert.Null(kql);
    }

    // ── String escaping ──────────────────────────────────────────────────────

    [Fact]
    public void Field_Value_WithDoubleQuote_IsEscaped()
    {
        var filter = new FieldFilter { Field = "name", Operator = "contains", Value = "say \"hello\"" };
        string? kql = KqlTranslator.Translate(filter, MaxNodes);
        Assert.Equal("name contains \"say \\\"hello\\\"\"", kql);
    }

    [Fact]
    public void Field_Value_WithBackslash_IsEscaped()
    {
        var filter = new FieldFilter { Field = "name", Operator = "contains", Value = @"path\to\file" };
        string? kql = KqlTranslator.Translate(filter, MaxNodes);
        Assert.Equal("name contains \"path\\\\to\\\\file\"", kql);
    }

    [Fact]
    public void Tag_Key_WithDoubleQuote_IsEscaped()
    {
        var filter = new TagFilter { Key = "tag\"key", Value = null };
        string? kql = KqlTranslator.Translate(filter, MaxNodes);
        Assert.Equal("isnotnull(tags[\"tag\\\"key\"])", kql);
    }

    [Fact]
    public void Tag_Value_WithDoubleQuote_IsEscaped()
    {
        var filter = new TagFilter { Key = "owner", Value = "alice \"admin\"", Exact = true };
        string? kql = KqlTranslator.Translate(filter, MaxNodes);
        Assert.Equal("tags[\"owner\"] =~ \"alice \\\"admin\\\"\"", kql);
    }

    [Fact]
    public void TypeIn_Value_WithDoubleQuote_IsEscaped()
    {
        var filter = new TypeInFilter { Types = ["type/with\"quote"] };
        string? kql = KqlTranslator.Translate(filter, MaxNodes);
        Assert.Equal("type in~ (\"type/with\\\"quote\")", kql);
    }

    // ── Validation errors ────────────────────────────────────────────────────

    [Fact]
    public void Field_UnknownField_ThrowsArgumentException()
    {
        var filter = new FieldFilter { Field = "subscriptionId", Operator = "eq", Value = "x" };
        Assert.Throws<ArgumentException>(() => KqlTranslator.Translate(filter, MaxNodes));
    }

    [Fact]
    public void Field_UnknownOperator_ThrowsArgumentException()
    {
        var filter = new FieldFilter { Field = "name", Operator = "like", Value = "x" };
        Assert.Throws<ArgumentException>(() => KqlTranslator.Translate(filter, MaxNodes));
    }

    [Fact]
    public void And_EmptyConditions_ThrowsArgumentException()
    {
        var filter = new AndFilter { Conditions = [] };
        Assert.Throws<ArgumentException>(() => KqlTranslator.Translate(filter, MaxNodes));
    }

    [Fact]
    public void Or_EmptyConditions_ThrowsArgumentException()
    {
        var filter = new OrFilter { Conditions = [] };
        Assert.Throws<ArgumentException>(() => KqlTranslator.Translate(filter, MaxNodes));
    }

    [Fact]
    public void TypeIn_EmptyTypes_ThrowsArgumentException()
    {
        var filter = new TypeInFilter { Types = [] };
        Assert.Throws<ArgumentException>(() => KqlTranslator.Translate(filter, MaxNodes));
    }

    [Fact]
    public void MaxNodes_Exceeded_ThrowsArgumentException()
    {
        // Build a deeply nested AND tree with more nodes than the limit
        FilterNode current = new FieldFilter { Field = "name", Operator = "eq", Value = "x" };
        for (int i = 0; i < 5; i++)
        {
            current = new AndFilter { Conditions = [current, new FieldFilter { Field = "name", Operator = "eq", Value = "x" }] };
        }
        Assert.Throws<ArgumentException>(() => KqlTranslator.Translate(current, maxNodes: 3));
    }

    // ── BuildQuery ───────────────────────────────────────────────────────────

    [Fact]
    public void BuildQuery_WithNullFilter_ProducesQueryWithoutWhere()
    {
        string query = KqlTranslator.BuildQuery(null, 25, null, MaxNodes);
        Assert.Contains("Resources", query);
        Assert.DoesNotContain("| where", query);
        Assert.Contains("| limit 25", query);
    }

    [Fact]
    public void BuildQuery_WithFilter_ProducesQueryWithWhere()
    {
        var filter = new FieldFilter { Field = "name", Operator = "contains", Value = "test" };
        string query = KqlTranslator.BuildQuery(filter, 10, null, MaxNodes);
        Assert.Contains("| where name contains \"test\"", query);
        Assert.Contains("| limit 10", query);
    }

    [Fact]
    public void BuildQuery_LimitClamping_IsNotDoneByTranslator()
    {
        // The translator uses whatever limit is passed; clamping is the tool's responsibility.
        string query = KqlTranslator.BuildQuery(null, 200, null, MaxNodes);
        Assert.Contains("| limit 200", query);
    }

    // ── EscapeKqlString ──────────────────────────────────────────────────────

    [Theory]
    [InlineData("simple", "simple")]
    [InlineData("say \"hi\"", "say \\\"hi\\\"")]
    [InlineData(@"a\b", @"a\\b")]
    [InlineData("a\\\"b", "a\\\\\\\"b")]  // backslash followed by quote: a\"b → a\\\"b
    [InlineData("", "")]
    public void EscapeKqlString_ProducesCorrectOutput(string input, string expected)
    {
        Assert.Equal(expected, KqlTranslator.EscapeKqlString(input));
    }
}
