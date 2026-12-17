using Microsoft.EntityFrameworkCore;
using PaymentInstructions.Domain.UnitOfWork;
using PaymentInstructions.Infrastructure.Persistence.Context;

namespace PaymentInstructions.Infrastructure.Persistence.UnitOfWork;

/// <summary>Gives each unit of work its own DbContext from the context factory (TFG <c>PaymentProcessorUnitOfWorkFactory</c>).</summary>
internal sealed class PaymentInstructionsUnitOfWorkFactory(IDbContextFactory<PaymentInstructionsDbContext> dbContextFactory)
    : IUnitOfWorkFactory<IPaymentInstructionsUnitOfWork>
{
    public IPaymentInstructionsUnitOfWork Create() => new PaymentInstructionsUnitOfWork(dbContextFactory.CreateDbContext());
}
