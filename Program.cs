
var example = """
Thing(car) ->
    | Kind(object)
    | Is(vehicle)
    | Has(wheels)
    | Has(metal)
    | Is(electric) if (Property(gas) is Not(Is(empty)))
""";

var logicEngine = new LogicEngine();
logicEngine.Incorporate(example);

var query = "Thing(car) is eletric?";
var result = logicEngine.Query(query);

Console.WriteLine($"Query: {query}");
Console.WriteLine($"Result: {result}");
