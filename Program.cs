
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

var other = """
Thing(mobile) ->
    | Kind(identity)
    | Is(movable)
    | Is(physical)
    | Has(location)
""";

var logicEngine = new LogicEngine();
logicEngine.Incorporate(example);
logicEngine.Incorporate(next);
logicEngine.Incorporate(other);

var query = "Thing(car) is physical?";
var result = logicEngine.Query(query);

Console.WriteLine($"Query: {query}");
Console.WriteLine($"Result: {result}");
