using EsportsTraining.Api.Controllers;
using EsportsTraining.Domain.Training;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
namespace EsportsTraining.Integration.Tests.Training;

public sealed class RequestValidationTests
{
    private static ModelStateDictionary Validate(object model)
    {
        using var services = new ServiceCollection().AddLogging().AddControllers().Services.BuildServiceProvider();
        var context = new ActionContext(new DefaultHttpContext { RequestServices = services }, new RouteData(), new ActionDescriptor(), new ModelStateDictionary());
        services.GetRequiredService<IObjectModelValidator>().Validate(context, null, "", model);
        return context.ModelState;
    }
    [Fact]
    public void Record_request_metadata_works_in_Mvc_validation_pipeline()
    {
        Assert.True(Validate(new CreateSessionRequest(Guid.NewGuid(), "FixedTarget", "TargetCount", 30, "fixed-trial-count-v1", null)).IsValid);
        var evt = new ConnectivityLogEventRequest(Guid.NewGuid(), 0, ConnectivityState.Connected, 0, DateTimeOffset.UtcNow);
        Assert.True(Validate(new ConnectivityLogBatchRequest(new[] { evt })).IsValid);
        Assert.True(Validate(new SubmitSessionResultRequest("1", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, 0, 0, 0, false, true, new Dictionary<string, decimal>(), new[] { evt })).IsValid);
    }
    [Fact]
    public void Record_request_constraints_are_enforced_in_Mvc_pipeline()
    {
        Assert.False(Validate(new CreateSessionRequest(Guid.NewGuid(), null!, "Countdown", 60, "v", null)).IsValid);
        Assert.False(Validate(new ConnectivityLogBatchRequest(Array.Empty<ConnectivityLogEventRequest>())).IsValid);
        Assert.False(Validate(new ConnectivityLogBatchRequest(new[] { new ConnectivityLogEventRequest(Guid.NewGuid(), -1, ConnectivityState.Connected, 0, DateTimeOffset.UtcNow) })).IsValid);
        Assert.False(Validate(new SubmitSessionResultRequest("1", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, -1, 0, 0, false, true, new Dictionary<string, decimal>(), Array.Empty<ConnectivityLogEventRequest>())).IsValid);
    }
}
