using DailyBudget.Application.DTOs;

namespace DailyBudget.Application.Abstractions;

public interface IEnvironmentInfo
{
    bool IsDevelopment { get; }
    string EnvironmentName { get; }
}

/// <summary>Dış servis çağrılarını loglamak için ince soyutlama.</summary>
public interface IAppLogger
{
    void Info(string message, params object?[] args);
    void Warn(string message, params object?[] args);
    void Error(Exception? ex, string message, params object?[] args);
}
