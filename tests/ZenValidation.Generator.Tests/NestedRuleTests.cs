namespace ZenValidation.Generator.Tests;

public sealed record Row(int[] Amounts);
public sealed record Matrix(Row[][] Cells);

[ZenValidator]
public sealed partial class RowRules : Validator<Row>
{
    protected override void DefineRules(RuleBuilder<Row> rules)
        => rules.For(x => x.Amounts).ForEachValue<int>(a => a.GreaterThan(0));
}

[ZenValidator]
public sealed partial class MatrixRules : Validator<Matrix>
{
    protected override void DefineRules(RuleBuilder<Matrix> rules)
        => rules.For(m => m.Cells).ForEachValue<Row[]>(rows => rows.ForEachValue<Row>(row => row.SetValidator<RowRules>()));
}

public record Batch(Row[] Rows);

[ZenValidator]
public sealed partial class BatchRules(Lookup lookup) : Validator<Batch>
{
    protected override void DefineRules(RuleBuilder<Batch> rules)
    {
        rules.For(m => m.Rows).ForEachValue<Row>(row => row.Cascade(CascadeMode.Stop)
            .SetValidator<RowRules>().MustAsync((m, v, ct) => lookup.Check(v.Amounts.Length)));
        rules.For(m => m.Rows).ForEach<Row>(row =>
            row.RuleSet("final", f => f.For(x => x.Amounts).NotEmpty()));
    }
}

public class NestedRuleTests
{
    [Fact]
    public void ChildMappingRetainsAllIndices()
    {
        var matrix = new Matrix([[], [new([1]), new([2]), new([1, 2, 3, 0])]]);
        var result = MatrixRules.Validate(matrix);
        Assert.Equal(1, result.Count);
        Assert.Equal("Cells[1][2].Amounts[3]", result[0].PropertyPath);
    }

    [Fact]
    public async Task SyncFailuresOnlyStopTheFailedElementBeforeIo()
    {
        var lookup = new Lookup();
        var rules = new BatchRules(lookup);
        var batch = new Batch([new([0]), new([1, 2, 3]), new([])]);
        var ct = TestContext.Current.CancellationToken;
        var result = await rules.ValidateAsync(batch, ct);
        Assert.Equal(2, lookup.Calls);
        Assert.Equal(2, result.Count);
        Assert.Equal("Rows[0].Amounts[0]", result[0].PropertyPath);
        Assert.Equal("Rows[2]", result[1].PropertyPath);
        result = await rules.ValidateAsync(batch, ct, "final");
        Assert.Equal(2, lookup.Calls);
        Assert.Equal(1, result.Count);
        Assert.Equal("Rows[2].Amounts", result[0].PropertyPath);
    }
}
