namespace Warehouse.Core.Api;

/// <summary>Every failure falls into exactly one class, with one behaviour each (docs/RELIABILITY.md).</summary>
public enum ErrorClass
{
    /// <summary>No network, timeout, 502–504, 429, a key still in use. Retried, then a Retry button; same key.</summary>
    Transient,

    /// <summary>A definite "no" from a business rule. Show the detail, refresh, don't retry.</summary>
    Rejected,

    /// <summary>403 or 404: the list was reassigned, voided or moved out of scope.</summary>
    Gone,

    /// <summary>401: log in again and resume.</summary>
    Auth,

    /// <summary>500, a reused key with another body, anything unexpected. Generic message with the error ID.</summary>
    Bug,
}
