using System.Net;
using Microsoft.AspNetCore.Http;
using RoleRadar.Web.Places;

namespace RoleRadar.Tests;

/// <summary>#63: lookups on the API count against the client's address; a page's circuit has a key of its own.</summary>
public class VisitorKeysTests
{
    [Fact]
    public void A_request_counts_against_its_client_address()
    {
        var http = new DefaultHttpContext();
        http.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.9");

        Assert.Equal("ip:203.0.113.9", VisitorKeys.For(http).Value);
    }

    [Fact]
    public void Without_a_request_each_scope_gets_a_key_of_its_own() =>
        Assert.NotEqual(VisitorKeys.For(null).Value, VisitorKeys.For(null).Value);
}
