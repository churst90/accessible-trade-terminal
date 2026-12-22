namespace AccessibleTrader.Core.PineScript.Runtime;

public static partial class PineBuiltinRegistry
{
    private static void RegisterMatrices()
    {
        Register("matrix.new", (ctx, args) =>
        {
            int rows = IntParam(args, 0, 0);
            int cols = IntParam(args, 1, 0);
            var initial = Arg(args, 2);
            return PineValue.ReferenceValue(new PineMatrix(rows, cols, initial, ctx.Options.MaxCollectionElements));
        });

        Register("matrix.get", (ctx, args) =>
        {
            var matrix = MatrixAt(args, 0);
            return matrix.Get(IntParam(args, 1, 0), IntParam(args, 2, 0));
        });

        Register("matrix.set", (ctx, args) =>
        {
            var matrix = MatrixAt(args, 0);
            matrix.Set(IntParam(args, 1, 0), IntParam(args, 2, 0), Arg(args, 3), ctx.Run);
            return PineValue.Na;
        });

        Register("matrix.rows", (ctx, args) =>
            PineValue.NumberValue(MatrixAt(args, 0).Rows));

        Register("matrix.columns", (ctx, args) =>
            PineValue.NumberValue(MatrixAt(args, 0).Columns));

        Register("matrix.elements_count", (ctx, args) =>
            PineValue.NumberValue(MatrixAt(args, 0).ElementsCount));

        Register("matrix.add_row", (ctx, args) =>
        {
            var matrix = MatrixAt(args, 0);
            int index = Present(args, 1, out var rowArg) && !double.IsNaN(rowArg.Number)
                ? (int)Math.Truncate(rowArg.Number)
                : matrix.Rows;
            matrix.AddRow(index, OptionalArray(args, 2), ctx.Run);
            return PineValue.Na;
        });

        Register("matrix.remove_row", (ctx, args) =>
        {
            var matrix = MatrixAt(args, 0);
            int index = Present(args, 1, out var rowArg) && !double.IsNaN(rowArg.Number)
                ? (int)Math.Truncate(rowArg.Number)
                : matrix.Rows - 1;
            var removed = matrix.RemoveRow(index, ctx.Run);
            return PineValue.ReferenceValue(new PineArray(removed, matrix.MaxElements));
        });

        Register("matrix.add_col", (ctx, args) =>
        {
            var matrix = MatrixAt(args, 0);
            int index = Present(args, 1, out var colArg) && !double.IsNaN(colArg.Number)
                ? (int)Math.Truncate(colArg.Number)
                : matrix.Columns;
            matrix.AddCol(index, OptionalArray(args, 2), ctx.Run);
            return PineValue.Na;
        });

        Register("matrix.remove_col", (ctx, args) =>
        {
            var matrix = MatrixAt(args, 0);
            int index = Present(args, 1, out var colArg) && !double.IsNaN(colArg.Number)
                ? (int)Math.Truncate(colArg.Number)
                : matrix.Columns - 1;
            var removed = matrix.RemoveCol(index, ctx.Run);
            return PineValue.ReferenceValue(new PineArray(removed, matrix.MaxElements));
        });

        Register("matrix.row", (ctx, args) =>
        {
            var matrix = MatrixAt(args, 0);
            int row = IntParam(args, 1, 0);
            return PineValue.ReferenceValue(new PineArray(matrix.RowValues(row), matrix.MaxElements));
        });

        Register("matrix.col", (ctx, args) =>
        {
            var matrix = MatrixAt(args, 0);
            int col = IntParam(args, 1, 0);
            return PineValue.ReferenceValue(new PineArray(matrix.ColValues(col), matrix.MaxElements));
        });

        Register("matrix.copy", (ctx, args) =>
            PineValue.ReferenceValue(MatrixAt(args, 0).Copy()));

        Register("matrix.fill", (ctx, args) =>
        {
            var matrix = MatrixAt(args, 0);
            var value = Arg(args, 1);
            int fromRow = IntParam(args, 2, 0);
            int toRow = IntParam(args, 3, matrix.Rows - 1);
            int fromCol = IntParam(args, 4, 0);
            int toCol = IntParam(args, 5, matrix.Columns - 1);
            matrix.Fill(value, fromRow, toRow, fromCol, toCol, ctx.Run);
            return PineValue.Na;
        });
    }

    private static PineMatrix MatrixAt(PineValue[] args, int index)
    {
        if (index >= args.Length || args[index].Reference is not PineMatrix matrix)
            throw new PineRuntimeException(PineErrorCodes.NaCollection, "The matrix is na");
        return matrix;
    }

    private static IReadOnlyList<PineValue>? OptionalArray(PineValue[] args, int index)
    {
        if (!Present(args, index, out var value)) return null;
        if (value.Reference is PineArray array) return array.Items;
        if (value.Reference is null && double.IsNaN(value.Number)) return null;
        throw new PineRuntimeException(PineErrorCodes.NaCollection, "This value is not an array");
    }
}
