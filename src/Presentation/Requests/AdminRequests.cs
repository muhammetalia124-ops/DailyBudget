namespace DailyBudget.Presentation.Requests;

public sealed record SetActiveRequest(bool IsActive);
public sealed record DeleteUserRequest(string ConfirmationEmail);
public sealed record AddAdminRequest(string Email);
public sealed record CategoryTemplateRequest(string Name, string Kind, bool IsActive, int SortOrder);
