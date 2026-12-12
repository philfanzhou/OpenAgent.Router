namespace OpenAgent.Router;

public class InMemoryRouteTable : IRouteTable
{
    private const string DefaultWorkflowEndpoint = "http://localhost:5003";
    private const string DefaultEngineEndpoint = "http://localhost:5208";
    private readonly IConfiguration _config;

    public InMemoryRouteTable(IConfiguration config)
    {
        _config = config;
    }

    public string? GetTargetEndpoint(string intent)
    {
        var settings = _config.GetSection("RouterSettings:Routing");
        return intent switch
        {
            "workflow" => settings["WorkflowEndpoint"] ?? DefaultWorkflowEndpoint,
            _ => settings["EngineEndpoint"] ?? DefaultEngineEndpoint
        };
    }

}
