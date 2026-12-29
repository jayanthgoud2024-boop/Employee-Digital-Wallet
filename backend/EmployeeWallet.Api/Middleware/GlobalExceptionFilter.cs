using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace EmployeeWallet.Api.Middleware;

public class GlobalExceptionFilter : IExceptionFilter
{
    private readonly ILogger<GlobalExceptionFilter> _logger;
    private readonly IHostEnvironment _environment;

    public GlobalExceptionFilter(ILogger<GlobalExceptionFilter> logger, IHostEnvironment environment)
    {
        _logger = logger;
        _environment = environment;
    }

    public void OnException(ExceptionContext context)
    {
        _logger.LogError(context.Exception, "Unhandled exception processing {Method} {Path}",
            context.HttpContext.Request.Method, context.HttpContext.Request.Path);

        var statusCode = context.Exception is UnauthorizedAccessException
            ? StatusCodes.Status401Unauthorized
            : StatusCodes.Status500InternalServerError;

        context.Result = new ObjectResult(new
        {
            status = statusCode,
            error = _environment.IsDevelopment() ? context.Exception.Message : "An unexpected error occurred."
        })
        {
            StatusCode = statusCode
        };

        context.ExceptionHandled = true;
    }
}
