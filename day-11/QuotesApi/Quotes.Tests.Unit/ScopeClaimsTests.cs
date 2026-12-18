using System.Security.Claims;
using FluentAssertions;
using QuotesApi.Authorization;

namespace Quotes.Tests.Unit;

// Unit tests for ScopeClaims.HasScope, the check behind the "can-edit-quotes" policy.
// It must accept the permission from BOTH token types: our own tokens ("scope" claim) and
// Microsoft Entra tokens ("scp" claim, several permissions separated by spaces).
// Before this check existed, every Entra user got 403 when creating a quote.
public class ScopeClaimsTests
{
    // Builds a user whose token contains one claim (or none when type is null).
    private static ClaimsPrincipal User(string? type, string? value) =>
        new(new ClaimsIdentity(
            type is null ? [] : [new Claim(type, value!)], "test"));

    // [Theory] runs the same test once per [InlineData] row.
    [Theory]
    // Our own login token.
    [InlineData("scope", "quotes.write", true)]
    // Entra token with only this permission.
    [InlineData("scp", "quotes.write", true)]
    // Entra token with several permissions in one claim: the real-world case that was broken.
    [InlineData("scp", "quotes.read quotes.write", true)]
    // Extra spaces must not matter.
    [InlineData("scp", "  quotes.read   quotes.write ", true)]
    // Has a permission, but not the one needed.
    [InlineData("scp", "quotes.read", false)]
    // A longer name that merely starts with "quotes.write" must NOT count.
    [InlineData("scp", "quotes.writer", false)]
    // Case matters: permission names are compared exactly.
    [InlineData("scp", "Quotes.Write", false)]
    // The right value in an unrelated claim must not count.
    [InlineData("roles", "quotes.write", false)]
    public void HasScope_checks_scope_and_scp_claims(string type, string value, bool expected)
    {
        ScopeClaims.HasScope(User(type, value), "quotes.write").Should().Be(expected);
    }

    // A token with no permission claims at all is denied, not a crash.
    [Fact]
    public void HasScope_without_any_scope_claim_returns_false()
    {
        ScopeClaims.HasScope(User(null, null), "quotes.write").Should().BeFalse();
    }
}
