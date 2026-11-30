using PaymentInstructions.Application.Models.Configuration;
using PaymentInstructions.Domain.Observability.Metrics;

namespace PaymentInstructions.UnitTests.Application.Models.Configuration;

public sealed class WorkerOptionsTests
{
    [Theory]
    [InlineData(WorkerNames.ActivationConsumer)]
    [InlineData(WorkerNames.InstructionCreator)]
    [InlineData(WorkerNames.InstructionSubmitter)]
    [InlineData(WorkerNames.ArchiveJob)]
    public void IsSelected_NoOnlyList_SelectsEveryWorker(string worker)
    {
        Assert.True(new WorkerOptions().IsSelected(worker));
    }

    [Fact]
    public void IsSelected_OnlyListGiven_SelectsJustThoseWorkers()
    {
        WorkerOptions options = new() { Only = [WorkerNames.InstructionCreator] };

        Assert.True(options.IsSelected(WorkerNames.InstructionCreator));
        Assert.False(options.IsSelected(WorkerNames.InstructionSubmitter));
        Assert.False(options.IsSelected(WorkerNames.ActivationConsumer));
    }

    [Fact]
    public void IsSelected_IgnoresCase()
    {
        WorkerOptions options = new() { Only = ["Instruction-Creator"] };

        Assert.True(options.IsSelected(WorkerNames.InstructionCreator));
    }
}
