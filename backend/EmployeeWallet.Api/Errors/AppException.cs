namespace EmployeeWallet.Api.Errors;

public class AppException : Exception
{
    public int StatusCode { get; }
    public string? Code { get; }

    public AppException(string message, int statusCode = StatusCodes.Status400BadRequest, string? code = null)
        : base(message)
    {
        StatusCode = statusCode;
        Code = code;
    }
}
