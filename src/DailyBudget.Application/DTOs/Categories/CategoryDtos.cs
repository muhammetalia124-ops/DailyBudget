namespace DailyBudget.Application.DTOs.Categories;

public record CategoryDto(Guid Id, string Name, string? Color, string? Icon, int SortOrder, int TransactionCount);
public record SaveCategoryRequest(string Name, string? Color, string? Icon);
public record TemplateCategoryDto(Guid Id, string Name, string? Color, string? Icon, int SortOrder);
