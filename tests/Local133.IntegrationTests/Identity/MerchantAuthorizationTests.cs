using System.Reflection;
using Local133.Application.Auth;
using Local133.Web.Areas.Merchant.Controllers;
using Local133.Web.Controllers;
using Local133.Web.Hubs;
using Local133.Web.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Local133.IntegrationTests.Identity;

/// <summary>
/// Guardia de la 8.2: todo lo del vendedor lleva una de las dos políticas (<c>MerchantArea</c> o <c>MerchantOwner</c>)
/// y nada vuelve a <c>Roles = Merchant</c>, que dejaría fuera al vendedor adicional o, peor, lo dejaría entrar donde no
/// debe si alguien agrega el rol a la lista. Sin SQL Server: corre en CI.
/// </summary>
public class MerchantAuthorizationTests
{
    private static readonly string[] Policies = [AuthorizationPolicies.MerchantArea, AuthorizationPolicies.MerchantOwner];

    /// <summary>Lo que puede abrir el vendedor adicional; todo lo demás del área es solo del dueño.</summary>
    private static readonly Type[] SellerTypes =
    [
        typeof(ChargeController),
        typeof(SalesController),
        typeof(Local133.Web.Areas.Merchant.Controllers.HomeController),
        typeof(ProductPhotosController),
        // «Notificaciones» (9.1): el dispositivo es de la persona.
        typeof(NotificationsController),
        typeof(SalesApiController),
        typeof(SalesHub),
    ];

    public static TheoryData<Type> MerchantTypes()
    {
        var types = typeof(SalesHub).Assembly.GetTypes()
            .Where(t => !t.IsAbstract && typeof(ControllerBase).IsAssignableFrom(t)
                && t.GetCustomAttribute<AreaAttribute>()?.RouteValue == "Merchant")
            .Append(typeof(SalesApiController))
            .Append(typeof(SubscriptionChargesApiController))
            .Append(typeof(SalesHub));
        var data = new TheoryData<Type>();
        foreach (var type in types)
        {
            data.Add(type);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(MerchantTypes))]
    public void Cada_controlador_del_vendedor_lleva_su_politica(Type type)
    {
        var policy = Assert.Single(type.GetCustomAttributes<AuthorizeAttribute>()).Policy;

        Assert.Contains(policy, Policies);
        Assert.Equal(SellerTypes.Contains(type) ? AuthorizationPolicies.MerchantArea : AuthorizationPolicies.MerchantOwner, policy);
    }

    [Theory]
    [MemberData(nameof(MerchantTypes))]
    public void Ninguno_usa_el_rol_Merchant_ni_deja_pasar_anonimos(Type type)
    {
        var members = new MemberInfo[] { type }.Concat(type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly));
        foreach (var member in members)
        {
            Assert.DoesNotContain(member.GetCustomAttributes<AuthorizeAttribute>(),
                a => a.Roles?.Split(',').Contains(Roles.Merchant) == true);
            Assert.Null(member.GetCustomAttribute<AllowAnonymousAttribute>());
        }
    }

    [Fact]
    public void La_exportacion_a_Excel_es_solo_del_dueno()
    {
        var export = typeof(SalesController).GetMethod(nameof(SalesController.Export))!;

        Assert.Equal(AuthorizationPolicies.MerchantOwner, Assert.Single(export.GetCustomAttributes<AuthorizeAttribute>()).Policy);
    }
}
