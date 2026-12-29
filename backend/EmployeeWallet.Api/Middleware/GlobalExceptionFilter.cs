using EmployeeWallet.Api.Errors;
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
        if (context.Exception is AppException appEx)
        {
            _logger.LogWarning("Business error {StatusCode} ({Code}): {Message}", appEx.StatusCode, appEx.Code, appEx.Message);
            context.Result = new ObjectResult(new
            {
                status = appEx.StatusCode,
                code = appEx.Code,
                error = appEx.Message
            })
            {
                StatusCode = appEx.StatusCode
            };
            context.ExceptionHandled = true;
            return;
        }

        _logger.LogError(context.Exception, "Unhandled exception processing {Method} {Path}",
            context.HttpContext.Request.Method, context.HttpContext.Request.Path);

        var statusCode = context.Exception is UnauthorizedAccessException
            ? StatusCodes.Status401Unauthorized
            : StatusCodes.Status500InternalServerError;

        context.Result = new ObjectResult(new
        {
            status = statusCode,
            code = (string?)"INTERNAL_ERROR",
            error = _environment.IsDevelopment() && statusCode != 500 ? context.Exception.Message : "An unexpected error occurred."
        })
        {
            StatusCode = statusCode
        };

        context.ExceptionHandled = true;
    }
}
