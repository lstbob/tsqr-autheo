using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using TSQR.Autheo.WebApi.Controllers;

namespace TSQR.Autheo.Tests;

public class InternalUsersRouteTests
{
    private const string Route = "/internal/users/roles";

    [Fact]
    public void GET_internal_users_roles_is_routed_to_the_role_listing()
    {
        var routed = RoutedActions().Where(a => a.Verb == "GET" && a.Template == Route).ToList();

        var action = Assert.Single(routed);
        Assert.Equal(typeof(InternalUsersController), action.Method.DeclaringType);
    }

    [Fact]
    public void No_route_under_api_lists_user_roles()
    {
        var roleRoutes = RoutedActions()
            .Where(a => a.Template.Contains("roles", StringComparison.OrdinalIgnoreCase))
            .ToList();

        Assert.All(roleRoutes, a => Assert.Equal(Route, a.Template));
        Assert.DoesNotContain(RoutedActions(), a =>
            a.Template.StartsWith("/api", StringComparison.OrdinalIgnoreCase)
            && a.Template.Contains("roles", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Each_item_has_exactly_the_properties_Sub_and_Role()
    {
        var action = RoutedActions().Single(a => a.Template == Route).Method;
        var pageType = action.GetCustomAttributes<ProducesResponseTypeAttribute>()
            .Single(a => a.StatusCode == 200).Type;

        var items = pageType.GetProperty("Items");
        Assert.NotNull(items);
        var itemType = items!.PropertyType.GetGenericArguments().Single();

        var names = itemType.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToList();
        Assert.Equal(["Role", "Sub"], names);
    }

    private static IEnumerable<(string Verb, string Template, MethodInfo Method)> RoutedActions()
    {
        foreach (var type in typeof(InternalUsersController).Assembly.GetTypes()
                     .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract))
        {
            var prefix = type.GetCustomAttribute<RouteAttribute>()?.Template ?? string.Empty;
            foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                foreach (var attribute in method.GetCustomAttributes<HttpMethodAttribute>())
                {
                    var template = attribute.Template ?? string.Empty;
                    var full = template.StartsWith('/')
                        ? template
                        : "/" + string.Join('/', new[] { prefix, template }.Where(s => s.Length > 0)).TrimStart('/');
                    foreach (var verb in attribute.HttpMethods)
                        yield return (verb.ToUpperInvariant(), full, method);
                }
        }
    }
}
