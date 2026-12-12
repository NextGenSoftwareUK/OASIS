# Operation switch (`OASIS_DISABLED_OPERATIONS`)

Takes individual operations out of service on WEB4, WEB5 and WEB6 without a new build, for example during maintenance or
an incident. It is an environment variable on each service, empty by default, and read once at startup, so a change takes
effect when the service restarts.

Entries are separated by commas, semicolons or new lines:

| Entry | Takes out of service |
|---|---|
| `/api/reports*` | every request whose path starts with `/api/reports` |
| `DELETE /api/reports/*` | the same, for one HTTP method |
| `/reports.ReportService/Create` | one gRPC method (`/reports.ReportService/*` for the whole service) |
| `/graphql*` or `/mcp*` | a whole endpoint |
| `graphql:createReport` | one root GraphQL field |
| `mcp:report_create` | one MCP tool |

- `*` matches any characters, including `/`. Letter case is ignored, and so is a trailing `/` on a path.
- Disabled requests and tools answer **503** with `errorCode: "OPERATION_DISABLED"`. A disabled GraphQL field returns an
  error with the same code inside a normal GraphQL response.
- The generated gRPC and GraphQL versions of a REST route are disabled together with the route. Handwritten gRPC services
  and GraphQL fields need their own entry.
- An entry that cannot be read stops the service from starting, so a typing mistake is never taken for a disabled operation.
- To put operations back, remove their entries (or the variable) and restart the service.

Code: `OASIS Architecture/RestTransport/OperationSwitch.cs`. Tests, run once per API:

```bash
dotnet test "OASIS Architecture/RestTransport.Tests/RestTransport.Tests.csproj" -p:Api=WEB4
```

Use `-p:Api=WEB5` or `-p:Api=WEB6` for the others, and delete the test project's `bin` and `obj` folders in between: the
generated gRPC types differ for each API.
