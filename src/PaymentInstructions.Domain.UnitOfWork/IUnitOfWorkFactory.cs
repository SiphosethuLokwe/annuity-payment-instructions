namespace PaymentInstructions.Domain.UnitOfWork;

/// <summary>
/// Creates a fresh unit of work (TFG <c>Tfg.UnitOfWork.Abstractions.IUnitOfWorkFactory</c>). Handlers never get a unit
/// of work injected: they create one per run and dispose it, so its lifetime is visible in the code.
/// </summary>
public interface IUnitOfWorkFactory<out TUnitOfWork>
    where TUnitOfWork : IDisposable
{
    TUnitOfWork Create();
}
