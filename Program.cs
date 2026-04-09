
var example = """
Thing(car) ->
    | Kind(object)
    | Is(vehicle)
    | Has(wheels)
    | Has(metal)
    | Is(electric) if (Property(gas) is Not(Is(empty)))
""";

var next = """
Thing(vehicle) ->
    | Kind(object)
    | Is(mobile)
    | Is(transportation)
""";

var logicEngine = new LogicEngine();
logicEngine.Incorporate(example);
logicEngine.Incorporate(next);

var query = "Thing(car) is mobile?";
var result = logicEngine.Query(query);

Console.WriteLine($"Query: {query}");
Console.WriteLine($"Result: {result}");
