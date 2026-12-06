using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Zira.Data.Enums;
using Zira.Services.Transaction.Internals;

namespace Zira.Services.Tests.Transaction;

public class TransactionServiceTests
{
    [Fact]
    public async Task GetTransactionsAsync_ShouldReturnFilteredTransactions()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var dbContext = TestHelpers.CreateDbContext();
        var idService = TestHelpers.CreateIdGenerationService();
        var currencyConverter = TestHelpers.CreateCurrencyConverterService();
        var mockUserManager = TestHelpers.CreateMockUserManager();

        dbContext.Transactions.AddRange(
            new Data.Models.Transaction
            {
                Id = Guid.NewGuid(), UserId = userId, Type = TransactionType.Expense, Category = Categories.Food,
                Amount = 50, Date = DateTime.UtcNow,
            },
            new Data.Models.Transaction
            {
                Id = Guid.NewGuid(), UserId = userId, Type = TransactionType.Income, Amount = 100,
                Date = DateTime.UtcNow
            },
            new Data.Models.Transaction
            {
                Id = Guid.NewGuid(), UserId = userId, Type = TransactionType.Expense, Category = Categories.Utilities,
                Amount = 30, Date = DateTime.UtcNow
            }
        );
        await dbContext.SaveChangesAsync();

        var service = new TransactionService(dbContext, idService, currencyConverter, mockUserManager);

        // Act
        var result = await service.GetTransactionsAsync(userId, 1, 10, Categories.Food);

        // Assert
        result.Should().HaveCount(1);
        result[0].Category.Should().Be(Categories.Food);
    }


    [Fact]
    public async Task GetTransactionByIdAsync_OnExistingTransaction_ShouldReturnTransaction()
    {
        var userId = Guid.NewGuid();
        var transactionId = Guid.NewGuid();
        var dbContext = TestHelpers.CreateDbContext();
        var idService = TestHelpers.CreateIdGenerationService();
        var currencyConverter = TestHelpers.CreateCurrencyConverterService();
        var mockUserManager = TestHelpers.CreateMockUserManager();


        dbContext.Transactions.Add(new Data.Models.Transaction
            { Id = transactionId, TransactionId = "20250320091998", UserId = userId, Amount = 200, Date = DateTime.UtcNow });
        await dbContext.SaveChangesAsync();

        var service = new TransactionService(dbContext, idService, currencyConverter, mockUserManager
        );
        var result = await service.GetTransactionByIdAsync(transactionId, userId);

        result.Should().NotBeNull();
        result.Id.Should().Be(transactionId);
    }

    [Fact]
    public async Task GetTransactionByIdAsync_OnNonExistingTransaction_ShouldReturnNull()
    {
        var dbContext = TestHelpers.CreateDbContext();
        var idService = TestHelpers.CreateIdGenerationService();
        var currencyConverter = TestHelpers.CreateCurrencyConverterService();
        var mockUserManager = TestHelpers.CreateMockUserManager();

        var service = new TransactionService(dbContext, idService, currencyConverter, mockUserManager
        );

        var result = await service.GetTransactionByIdAsync(Guid.NewGuid(), Guid.NewGuid());

        result.Should().BeNull();
    }

    [Fact]
    public async Task AddTransactionAsync_ShouldAddTransaction()
    {
        var userId = Guid.NewGuid();
        var dbContext = TestHelpers.CreateDbContext();
        var idService = TestHelpers.CreateIdGenerationService();
        var currencyConverter = TestHelpers.CreateCurrencyConverterService();
        var mockUserManager = TestHelpers.CreateMockUserManager();

        await dbContext.Currencies.AddAsync(new Data.Models.Currency
        {
            Code = "USD",
            Name = "US Dollar",
            Symbol = "$"
        });
        await dbContext.SaveChangesAsync();
        await dbContext.SaveChangesAsync();

        var service = new TransactionService(dbContext, idService, currencyConverter, mockUserManager);
        

        var transaction = new Data.Models.Transaction
        {
            Amount = 100,
            TransactionId = "20250320091998",
            Type = TransactionType.Income,
            Date = DateTime.UtcNow,
            CurrencyCode = "USD",
        };

        await service.AddTransactionAsync(transaction, userId);
        var addedTransaction = await dbContext.Transactions.FirstOrDefaultAsync(t => t.UserId == userId);

        addedTransaction.Should().NotBeNull();
        addedTransaction.Amount.Should().Be(100);
        addedTransaction.CurrencyCode.Should().Be("USD"); 
    }
    
    // Budget spending is calculated by BudgetService from the transactions.
    // TransactionService must never change the stored budget limit (that counted every expense twice).
    [Fact]
    public async Task AddExpenseTransaction_ShouldNotChangeStoredBudgetLimit()
    {
        var userId = Guid.NewGuid();
        var dbContext = TestHelpers.CreateDbContext();
        await SeedUsdAndBudgetAsync(dbContext, userId, Categories.Food, 200);

        var service = CreateService(dbContext);

        await service.AddTransactionAsync(NewExpense(Categories.Food, 50), userId);

        var budget = await dbContext.Budgets.SingleAsync(b => b.UserId == userId);
        budget.Amount.Should().Be(200);
        (await dbContext.Transactions.CountAsync(t => t.UserId == userId)).Should().Be(1);
    }

    [Fact]
    public async Task AddExpenseTransaction_OverBudget_ShouldStillBeSaved()
    {
        var userId = Guid.NewGuid();
        var dbContext = TestHelpers.CreateDbContext();
        await SeedUsdAndBudgetAsync(dbContext, userId, Categories.Entertainment, 30);

        var service = CreateService(dbContext);

        var act = () => service.AddTransactionAsync(NewExpense(Categories.Entertainment, 100), userId);

        await act.Should().NotThrowAsync();
        (await dbContext.Transactions.SingleAsync(t => t.UserId == userId)).Amount.Should().Be(100);
        (await dbContext.Budgets.SingleAsync(b => b.UserId == userId)).Amount.Should().Be(30);
    }

    [Fact]
    public async Task UpdateExpenseTransaction_ShouldNotChangeStoredBudgetLimit()
    {
        var userId = Guid.NewGuid();
        var transactionId = Guid.NewGuid();
        var dbContext = TestHelpers.CreateDbContext();
        await SeedUsdAndBudgetAsync(dbContext, userId, Categories.Food, 200);

        var existing = NewExpense(Categories.Food, 50);
        existing.Id = transactionId;
        existing.UserId = userId;
        dbContext.Transactions.Add(existing);
        await dbContext.SaveChangesAsync();

        var service = CreateService(dbContext);

        var changed = NewExpense(Categories.Food, 80);
        changed.Id = transactionId;
        await service.UpdateTransactionAsync(changed, userId);

        (await dbContext.Budgets.SingleAsync(b => b.UserId == userId)).Amount.Should().Be(200);
        (await dbContext.Transactions.FindAsync(transactionId))!.Amount.Should().Be(80);
    }

    [Fact]
    public async Task DeleteExpenseTransaction_ShouldNotChangeStoredBudgetLimit()
    {
        var userId = Guid.NewGuid();
        var transactionId = Guid.NewGuid();
        var dbContext = TestHelpers.CreateDbContext();
        await SeedUsdAndBudgetAsync(dbContext, userId, Categories.Food, 200);

        var existing = NewExpense(Categories.Food, 50);
        existing.Id = transactionId;
        existing.UserId = userId;
        dbContext.Transactions.Add(existing);
        await dbContext.SaveChangesAsync();

        var service = CreateService(dbContext);

        await service.DeleteTransactionAsync(transactionId, userId);

        (await dbContext.Budgets.SingleAsync(b => b.UserId == userId)).Amount.Should().Be(200);
        (await dbContext.Transactions.FindAsync(transactionId)).Should().BeNull();
    }

    [Fact]
    public async Task DeleteTransactionAsync_ShouldRemoveTransaction()
    {
        var userId = Guid.NewGuid();
        var transactionId = Guid.NewGuid();
        var dbContext = TestHelpers.CreateDbContext();
        var idService = TestHelpers.CreateIdGenerationService();
        var currencyConverter = TestHelpers.CreateCurrencyConverterService();
        var mockUserManager = TestHelpers.CreateMockUserManager();


        dbContext.Transactions.Add(new Data.Models.Transaction { Id = transactionId, UserId = userId, Amount = 50 });
        await dbContext.SaveChangesAsync();

        var service = new TransactionService(dbContext, idService, currencyConverter, mockUserManager
        );
        await service.DeleteTransactionAsync(transactionId, userId);

        var deletedTransaction = await dbContext.Transactions.FindAsync(transactionId);
        deletedTransaction.Should().BeNull();
    }

    [Fact]
    public async Task UpdateTransactionAsync_ShouldModifyTransaction()
    {
        var transactionId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var dbContext = TestHelpers.CreateDbContext();
        var idService = TestHelpers.CreateIdGenerationService();
        var currencyConverter = TestHelpers.CreateCurrencyConverterService();
        var mockUserManager = TestHelpers.CreateMockUserManager();


        dbContext.Transactions.Add(new Data.Models.Transaction
            { Id = transactionId, UserId = userId, Amount = 50, Remark = "Old Remark" });
        await dbContext.SaveChangesAsync();

        var service = new TransactionService(dbContext, idService, currencyConverter, mockUserManager
        );
        var updatedTransaction = new Data.Models.Transaction
            { Id = transactionId,             TransactionId = "20250320091998", UserId = userId, Amount = 100, Remark = "New Remark" };

        await service.UpdateTransactionAsync(updatedTransaction, userId);

        var modifiedTransaction = await dbContext.Transactions.FindAsync(transactionId);
        modifiedTransaction.Should().NotBeNull();
        modifiedTransaction.Amount.Should().Be(100);
        modifiedTransaction.Remark.Should().Be("New Remark");
    }
    
    [Fact]
    public async Task UpdateTransactionAsync_OnOtherUsersTransaction_ShouldThrowAndNotChange()
    {
        var ownerId = Guid.NewGuid();
        var attackerId = Guid.NewGuid();
        var transactionId = Guid.NewGuid();
        var dbContext = TestHelpers.CreateDbContext();

        dbContext.Transactions.Add(new Data.Models.Transaction
            { Id = transactionId, UserId = ownerId, Amount = 100, Date = DateTime.UtcNow });
        await dbContext.SaveChangesAsync();

        var service = new TransactionService(
            dbContext,
            TestHelpers.CreateIdGenerationService(),
            TestHelpers.CreateCurrencyConverterService(),
            TestHelpers.CreateMockUserManager());

        var forged = new Data.Models.Transaction { Id = transactionId, UserId = ownerId, Amount = 1 };

        var act = () => service.UpdateTransactionAsync(forged, attackerId);

        await act.Should().ThrowAsync<KeyNotFoundException>();
        (await dbContext.Transactions.FindAsync(transactionId))!.Amount.Should().Be(100);
    }

    [Fact]
    public async Task DeleteTransactionAsync_OnOtherUsersTransaction_ShouldNotDelete()
    {
        var ownerId = Guid.NewGuid();
        var attackerId = Guid.NewGuid();
        var transactionId = Guid.NewGuid();
        var dbContext = TestHelpers.CreateDbContext();

        dbContext.Transactions.Add(new Data.Models.Transaction
            { Id = transactionId, UserId = ownerId, Amount = 100, Date = DateTime.UtcNow });
        await dbContext.SaveChangesAsync();

        var service = CreateService(dbContext);

        await service.DeleteTransactionAsync(transactionId, attackerId);

        (await dbContext.Transactions.FindAsync(transactionId)).Should().NotBeNull();
    }

    private static TransactionService CreateService(Zira.Data.EntityContext dbContext)
    {
        return new TransactionService(
            dbContext,
            TestHelpers.CreateIdGenerationService(),
            TestHelpers.CreateCurrencyConverterService(),
            TestHelpers.CreateMockUserManager());
    }

    private static Data.Models.Transaction NewExpense(Categories category, decimal amount)
    {
        return new Data.Models.Transaction
        {
            Amount = amount,
            Type = TransactionType.Expense,
            Category = category,
            Date = DateTime.UtcNow,
            CurrencyCode = "USD",
        };
    }

    private static async Task SeedUsdAndBudgetAsync(
        Zira.Data.EntityContext dbContext,
        Guid userId,
        Categories category,
        decimal limit)
    {
        await dbContext.Currencies.AddAsync(new Data.Models.Currency
        {
            Code = "USD",
            Name = "US Dollar",
            Symbol = "$",
        });

        await dbContext.Budgets.AddAsync(new Data.Models.Budget
        {
            UserId = userId,
            Amount = limit,
            Category = category,
            Month = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1),
            CurrencyCode = "USD",
        });

        await dbContext.SaveChangesAsync();
    }
}