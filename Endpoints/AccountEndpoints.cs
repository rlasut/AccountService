using AccountService.Data;
using AccountService.Models;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace AccountService.Endpoints;

public static class AccountEndpoints
{
    public static void MapAccountEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/health", () => Results.Ok(new { status = "Healthy" }))
            .WithName("HealthCheck")
            .Produces(StatusCodes.Status200OK);

        app.MapPost("/accounts/{accountId}/transactions", async Task<Results<Created<AccountTransactionResponse>, Conflict<AccountTransactionResponse>, BadRequest<ApiErrorResponse>>> (string accountId, AccountTransactionRequest request, AccountServiceDbContext db) =>
        {
            var validationResults = new List<ValidationResult>();
            Validator.TryValidateObject(request, new ValidationContext(request), validationResults, true);

            if (validationResults.Count > 0)
            {
                var errors = validationResults
                    .SelectMany(v => v.MemberNames.DefaultIfEmpty(string.Empty), (v, name) => new KeyValuePair<string, string[]>(name, new[] { v.ErrorMessage ?? "Validation failed." }))
                    .GroupBy(kvp => kvp.Key)
                    .ToDictionary(g => g.Key, g => g.SelectMany(x => x.Value).ToArray());

                return TypedResults.BadRequest(new ApiErrorResponse
                {
                    Message = "The request contains invalid data.",
                    Errors = errors
                });
            }

            if (!string.Equals(accountId, request.AccountId, StringComparison.OrdinalIgnoreCase))
            {
                return TypedResults.BadRequest(new ApiErrorResponse
                {
                    Message = "The accountId in the route must match the accountId in the body."
                });
            }

            var existing = await db.Transactions
                .AsNoTracking()
                .FirstOrDefaultAsync(t => t.EventId == request.EventId);

            if (existing is not null)
            {
                return TypedResults.Conflict(MapToResponse(existing));
            }

            var transaction = new AccountTransactionEntity
            {
                Id = Guid.NewGuid(),
                EventId = request.EventId.Trim(),
                AccountId = accountId.Trim(),
                Type = request.Type.Trim().ToUpperInvariant(),
                Amount = request.Amount,
                Currency = request.Currency.Trim().ToUpperInvariant(),
                EventTimestamp = request.EventTimestamp,
                MetadataJson = request.Metadata is null || request.Metadata.Count == 0
                    ? null
                    : JsonSerializer.Serialize(request.Metadata)
            };

            var account = await db.Accounts
                .FirstOrDefaultAsync(a => a.AccountId == accountId);

            if (account is null)
            {
                account = new AccountEntity
                {
                    Id = Guid.NewGuid(),
                    AccountId = accountId,
                    Balance = 0m
                };

                db.Accounts.Add(account);
            }

            account.Balance += string.Equals(transaction.Type, "CREDIT", StringComparison.OrdinalIgnoreCase)
                ? transaction.Amount
                : -transaction.Amount;

            db.Transactions.Add(transaction);
            await db.SaveChangesAsync();

            return TypedResults.Created($"/accounts/{accountId}/transactions/{transaction.EventId}", MapToResponse(transaction));
        })
        .WithName("ApplyTransaction")
        .Accepts<AccountTransactionRequest>("application/json")
        .Produces<AccountTransactionResponse>(StatusCodes.Status201Created)
        .Produces<AccountTransactionResponse>(StatusCodes.Status409Conflict)
        .Produces<ApiErrorResponse>(StatusCodes.Status400BadRequest);

        app.MapGet("/accounts/{accountId}/balance", async Task<Results<Ok<AccountBalanceResponse>, NotFound<ApiErrorResponse>>> (string accountId, AccountServiceDbContext db) =>
        {
            var account = await db.Accounts
                .AsNoTracking()
                .FirstOrDefaultAsync(a => a.AccountId == accountId);

            if (account is null)
            {
                return TypedResults.NotFound(new ApiErrorResponse
                {
                    Message = "The requested account was not found."
                });
            }

            return TypedResults.Ok(new AccountBalanceResponse
            {
                AccountId = account.AccountId,
                Balance = account.Balance
            });
        })
        .WithName("GetAccountBalance")
        .Produces<AccountBalanceResponse>(StatusCodes.Status200OK)
        .Produces<ApiErrorResponse>(StatusCodes.Status404NotFound);

        app.MapGet("/accounts/{accountId}", async Task<Results<Ok<AccountDetailsResponse>, NotFound<ApiErrorResponse>>> (string accountId, AccountServiceDbContext db) =>
        {
            var account = await db.Accounts
                .AsNoTracking()
                .FirstOrDefaultAsync(a => a.AccountId == accountId);

            if (account is null)
            {
                return TypedResults.NotFound(new ApiErrorResponse
                {
                    Message = "The requested account was not found."
                });
            }

            var recentTransactions = await db.Transactions
                .AsNoTracking()
                .Where(t => t.AccountId == accountId)
                .OrderByDescending(t => t.EventTimestamp)
                .ThenByDescending(t => t.Id)
                .Take(10)
                .ToListAsync();

            return TypedResults.Ok(new AccountDetailsResponse
            {
                AccountId = account.AccountId,
                Balance = account.Balance,
                RecentTransactions = recentTransactions.Select(MapToResponse).ToList()
            });
        })
        .WithName("GetAccountDetails")
        .Produces<AccountDetailsResponse>(StatusCodes.Status200OK)
        .Produces<ApiErrorResponse>(StatusCodes.Status404NotFound);
    }

    private static AccountTransactionResponse MapToResponse(AccountTransactionEntity entity)
    {
        return new AccountTransactionResponse
        {
            EventId = entity.EventId,
            AccountId = entity.AccountId,
            Type = entity.Type,
            Amount = entity.Amount,
            Currency = entity.Currency,
            EventTimestamp = entity.EventTimestamp,
            Metadata = string.IsNullOrWhiteSpace(entity.MetadataJson)
                ? null
                : JsonSerializer.Deserialize<Dictionary<string, string>>(entity.MetadataJson)
        };
    }
}
