namespace HeavenArchitecture.Application.Common;

/// <summary>Framework-agnostic representation of an uploaded file.</summary>
public sealed record FileUpload(Stream Content, string FileName, string ContentType, long Length);
