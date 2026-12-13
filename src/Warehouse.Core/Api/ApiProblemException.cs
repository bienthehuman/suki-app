namespace Warehouse.Core.Api;

/// <summary>
/// Every failed call to Suki surfaces as this, with its <see cref="ErrorClass"/> decided once, by
/// <see cref="ProblemDetailsHandler"/>. ViewModels switch on <see cref="Class"/>, never on status codes.
/// </summary>
public sealed class ApiProblemException : Exception
{
    public ApiProblemException(ApiProblem problem, ErrorClass errorClass, Exception? inner = null)
        : base(Describe(problem, errorClass), inner)
    {
        Problem = problem;
        Class = errorClass;
    }

    public ApiProblem Problem { get; }

    public ErrorClass Class { get; }

    public int? Status => Problem.Status;

    public string? Slug => Problem.Slug;

    /// <summary>What to show the user: the server's detail, or a sentence for the class.</summary>
    public string UserMessage => Class switch
    {
        ErrorClass.Transient => "No connection. Tap Retry; it won't double-count.",
        ErrorClass.Auth => "Your session ended. Log in to carry on where you left off.",
        ErrorClass.Gone => Problem.Detail ?? "This list was reassigned or cancelled.",
        ErrorClass.Bug => Problem.ErrorId is { } id
            ? $"Something went wrong on our side. Error ID {id}."
            : "Something went wrong on our side.",
        _ => Problem.Detail ?? Problem.Title ?? "That didn't work.",
    };

    public static ApiProblemException Network(Exception inner) =>
        new(new ApiProblem(null, null, null, null, null, null), ErrorClass.Transient, inner);

    private static string Describe(ApiProblem problem, ErrorClass errorClass) =>
        $"{errorClass}: {problem.Status?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "no response"}"
        + (problem.Slug is null ? "" : $" {problem.Slug}")
        + (problem.Detail is null ? "" : $" ({problem.Detail})");
}
