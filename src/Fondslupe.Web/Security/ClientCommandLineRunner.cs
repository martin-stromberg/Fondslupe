using System.Text.Json;
using System.Text.Json.Serialization;
using Fondslupe.Web.Infrastructure;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fondslupe.Web.Security;

/// <summary>
/// Executes the local-only machine-client administration commands embedded in the server executable.
/// The runner accesses the operational SQLite database through local process/file permissions and never opens a network listener.
/// </summary>
public static class ClientCommandLineRunner
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>Determines whether the process arguments select the client-administration command family.</summary>
    /// <param name="args">Raw process arguments.</param>
    /// <returns><c>true</c> when the local client CLI should run instead of the web host.</returns>
    public static bool IsClientCommand(string[] args) => args.Length > 0 && string.Equals(args[0], "clients", StringComparison.Ordinal);

    /// <summary>Runs a client-administration command.</summary>
    /// <param name="args">Raw process arguments beginning with <c>clients</c>.</param>
    /// <param name="stdout">The standard-output writer for machine-readable JSON.</param>
    /// <param name="stderr">The standard-error writer for operator-readable failures.</param>
    /// <param name="configuration">Optional prebuilt configuration, primarily for tests.</param>
    /// <param name="contentRoot">Optional content root used for configuration discovery.</param>
    /// <returns>Zero on success, two on operator/configuration errors.</returns>
    public static Task<int> RunAsync(string[] args, TextWriter stdout, TextWriter stderr, IConfiguration? configuration = null, string? contentRoot = null)
    {
        try
        {
            // Validate before touching configuration or SQLite so rejected command lines never create
            // directories, run migrations or otherwise mutate the operational store as a side effect.
            if (args.Length < 2 || !IsKnownCommand(args[1]))
            {
                WriteUsage(stderr);
                return Task.FromResult(2);
            }

            ValidateArguments(args);

            // The packaged CLI must not silently provision a different database merely because the operator
            // started the executable from another working directory. Production discovery therefore defaults
            // to the application base directory; tests may pass an explicit content root.
            var effectiveContentRoot = contentRoot ?? AppContext.BaseDirectory;
            var effectiveConfiguration = configuration ?? CreateConfiguration(effectiveContentRoot);
            var dataDirectoryOverride = ReadOptionValues(args, "--data-directory").LastOrDefault();
            if (!string.IsNullOrWhiteSpace(dataDirectoryOverride))
            {
                effectiveConfiguration = new ConfigurationBuilder()
                    .AddConfiguration(effectiveConfiguration)
                    .AddInMemoryCollection(new Dictionary<string, string?> { ["Fondslupe:DataDirectory"] = dataDirectoryOverride })
                    .Build();
            }

            var database = new DatabaseInitializer(
                effectiveConfiguration,
                new CliWebHostEnvironment(effectiveContentRoot),
                NullLogger<DatabaseInitializer>.Instance);
            database.Initialize();
            var store = new ClientSecurityStore(database);
            return Task.FromResult(Execute(args, store, stdout, stderr));
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or IOException or UnauthorizedAccessException)
        {
            stderr.WriteLine(ex.Message);
            return Task.FromResult(2);
        }
    }

    private static int Execute(string[] args, ClientSecurityStore store, TextWriter stdout, TextWriter stderr)
    {
        if (args.Length < 2)
        {
            WriteUsage(stderr);
            return 2;
        }

        ValidateArguments(args);

        switch (args[1])
        {
            case "create":
                {
                    var name = RequireOption(args, "--name");
                    var scopes = SplitValues(ReadOptionValues(args, "--scopes"));
                    var ipRules = SplitValues(ReadOptionValues(args, "--ip-rule").Concat(ReadOptionValues(args, "--ip")));
                    var provisioned = store.CreateClient(name, scopes, ipRules);
                    WriteJson(stdout, new
                    {
                        client = ToDto(provisioned.Client),
                        token = provisioned.Token,
                        tokenDisplay = "one-time-only",
                    });
                    return 0;
                }

            case "list":
                {
                    WriteJson(stdout, store.ListClients().Select(ToDto).ToArray());
                    return 0;
                }

            case "set-scopes":
                {
                    var name = RequireOption(args, "--name");
                    var add = SplitValues(ReadOptionValues(args, "--add"));
                    var remove = SplitValues(ReadOptionValues(args, "--remove"));
                    if (add.Count == 0 && remove.Count == 0)
                    {
                        throw new InvalidOperationException("set-scopes requires at least one --add or --remove value.");
                    }

                    WriteJson(stdout, ToDto(store.SetScopes(name, add, remove)));
                    return 0;
                }

            case "set-ip-rules":
                {
                    var name = RequireOption(args, "--name");
                    var add = SplitValues(ReadOptionValues(args, "--add"));
                    var remove = SplitValues(ReadOptionValues(args, "--remove"));
                    if (add.Count == 0 && remove.Count == 0)
                    {
                        throw new InvalidOperationException("set-ip-rules requires at least one --add or --remove value.");
                    }

                    WriteJson(stdout, ToDto(store.SetIpRules(name, add, remove)));
                    return 0;
                }

            case "revoke":
                {
                    WriteJson(stdout, ToDto(store.RevokeClient(RequireOption(args, "--name"))));
                    return 0;
                }

            case "delete":
                {
                    WriteJson(stdout, ToDto(store.DeleteClient(RequireOption(args, "--name"))));
                    return 0;
                }

            case "rotate":
                {
                    var rotated = store.RotateClient(RequireOption(args, "--name"));
                    WriteJson(stdout, new
                    {
                        client = ToDto(rotated.Client),
                        token = rotated.Token,
                        tokenDisplay = "one-time-only",
                    });
                    return 0;
                }

            default:
                WriteUsage(stderr);
                return 2;
        }
    }

    private static IConfiguration CreateConfiguration(string contentRoot)
    {
        var environmentName = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ?? "Production";
        return new ConfigurationBuilder()
            .SetBasePath(contentRoot)
            .AddJsonFile("appsettings.json", optional: true, reloadOnChange: false)
            .AddJsonFile($"appsettings.{environmentName}.json", optional: true, reloadOnChange: false)
            .AddEnvironmentVariables()
            .Build();
    }

    private static bool IsKnownCommand(string command)
    {
        return command is "create" or "list" or "set-scopes" or "set-ip-rules" or "revoke" or "delete" or "rotate";
    }

    private static void ValidateArguments(string[] args)
    {
        var commandOptions = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal)
        {
            ["create"] = new(StringComparer.Ordinal) { "--name", "--scopes", "--ip-rule", "--ip", "--data-directory" },
            ["list"] = new(StringComparer.Ordinal) { "--data-directory" },
            ["set-scopes"] = new(StringComparer.Ordinal) { "--name", "--add", "--remove", "--data-directory" },
            ["set-ip-rules"] = new(StringComparer.Ordinal) { "--name", "--add", "--remove", "--data-directory" },
            ["revoke"] = new(StringComparer.Ordinal) { "--name", "--data-directory" },
            ["delete"] = new(StringComparer.Ordinal) { "--name", "--data-directory" },
            ["rotate"] = new(StringComparer.Ordinal) { "--name", "--data-directory" },
        };
        var allowedOptions = commandOptions[args[1]];
        for (var index = 2; index < args.Length; index++)
        {
            var option = args[index];
            if (!option.StartsWith("--", StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"Unknown or misplaced clients argument at position {index}.");
            }

            if (!allowedOptions.Contains(option))
            {
                // Rejecting valid-but-wrong options prevents dangerous silent no-ops such as using --add
                // during create and mistakenly believing a scope was granted.
                throw new InvalidOperationException($"Option at position {index} is not valid for clients {args[1]}.");
            }

            if (index + 1 >= args.Length || args[index + 1].StartsWith("--", StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"Missing value for option {option}.");
            }

            index++;
        }
    }

    private static string RequireOption(string[] args, string option)
    {
        var value = ReadOptionValues(args, option).LastOrDefault();
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"Missing required option {option}.");
        }

        return value;
    }

    private static IReadOnlyList<string> ReadOptionValues(string[] args, string option)
    {
        var values = new List<string>();
        for (var index = 0; index < args.Length - 1; index++)
        {
            if (string.Equals(args[index], option, StringComparison.Ordinal))
            {
                values.Add(args[index + 1]);
                index++;
            }
        }

        return values;
    }

    private static IReadOnlyList<string> SplitValues(IEnumerable<string> values)
    {
        return values
            .SelectMany(value => value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
    }

    private static object ToDto(MachineClient client)
    {
        return new
        {
            id = client.Id,
            name = client.Name,
            status = client.Status,
            scopes = client.Scopes,
            ipRules = client.IpRules,
            createdAtUtc = client.CreatedAtUtc,
            rotatedAtUtc = client.RotatedAtUtc,
            revokedAtUtc = client.RevokedAtUtc,
            deletedAtUtc = client.DeletedAtUtc,
            lastUsedAtUtc = client.LastUsedAtUtc,
        };
    }

    private static void WriteJson(TextWriter writer, object payload)
    {
        writer.WriteLine(JsonSerializer.Serialize(payload, JsonOptions));
    }

    private static void WriteUsage(TextWriter writer)
    {
        writer.WriteLine("Usage:");
        writer.WriteLine("  clients create --name <name> [--scopes <comma-separated-scopes>] [--ip-rule <ip-or-cidr>] [--data-directory <path>]");
        writer.WriteLine("  clients list [--data-directory <path>]");
        writer.WriteLine("  clients set-scopes --name <name> [--add <scopes>] [--remove <scopes>] [--data-directory <path>]");
        writer.WriteLine("  clients set-ip-rules --name <name> [--add <ip-or-cidr>] [--remove <ip-or-cidr>] [--data-directory <path>]");
        writer.WriteLine("  clients revoke --name <name> [--data-directory <path>]");
        writer.WriteLine("  clients rotate --name <name> [--data-directory <path>]");
        writer.WriteLine("  clients delete --name <name> [--data-directory <path>]");
    }

    private sealed class CliWebHostEnvironment(string contentRoot) : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "Fondslupe.Web";

        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();

        public string WebRootPath { get; set; } = string.Empty;

        public string EnvironmentName { get; set; } = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ?? "Production";

        public string ContentRootPath { get; set; } = contentRoot;

        public IFileProvider ContentRootFileProvider { get; set; } = new PhysicalFileProvider(contentRoot);
    }
}
