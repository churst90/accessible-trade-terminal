namespace AccessibleTrader.Core.PineScript.Runtime;

public static partial class PineBuiltinRegistry
{
    private static void RegisterMaps()
    {
        Register("map.new", (ctx, args) => PineValue.ReferenceValue(new PineMap(Math.Min(ctx.Options.MaxCollectionElements, PineLimits.MaxMapPairs))));

        Register("map.put", (ctx, args) =>
        {
            var map = MapAt(args, 0);
            return map.Put(Arg(args, 1), Arg(args, 2), ctx.Run);
        });

        Register("map.get", (ctx, args) =>
        {
            var map = MapAt(args, 0);
            return map.Get(Arg(args, 1));
        });

        Register("map.remove", (ctx, args) =>
        {
            var map = MapAt(args, 0);
            return map.Remove(Arg(args, 1), ctx.Run);
        });

        Register("map.contains", (ctx, args) =>
        {
            var map = MapAt(args, 0);
            return PineValue.BoolValue(map.ContainsKey(Arg(args, 1)));
        });

        Register("map.size", (ctx, args) =>
        {
            var map = MapAt(args, 0);
            return PineValue.NumberValue(map.Count);
        });

        Register("map.keys", (ctx, args) =>
        {
            var map = MapAt(args, 0);
            return PineValue.ReferenceValue(new PineArray(new List<PineValue>(map.KeysList), map.MaxElements));
        });

        Register("map.values", (ctx, args) =>
        {
            var map = MapAt(args, 0);
            return PineValue.ReferenceValue(new PineArray(new List<PineValue>(map.ValuesList), map.MaxElements));
        });

        Register("map.copy", (ctx, args) =>
        {
            var map = MapAt(args, 0);
            return PineValue.ReferenceValue(map.Copy());
        });

        Register("map.clear", (ctx, args) =>
        {
            var map = MapAt(args, 0);
            map.Clear(ctx.Run);
            return PineValue.Na;
        });

        Register("map.put_all", (ctx, args) =>
        {
            var map = MapAt(args, 0);
            var other = MapAt(args, 1);
            map.PutAll(other, ctx.Run);
            return PineValue.Na;
        });
    }

    private static PineValue Arg(PineValue[] args, int index) =>
        index < args.Length && !args[index].IsMissing ? args[index] : PineValue.Na;

    private static PineMap MapAt(PineValue[] args, int index)
    {
        if (index >= args.Length || args[index].Reference is not PineMap map)
            throw new PineRuntimeException(PineErrorCodes.NaCollection, "The map is na");
        return map;
    }
}
