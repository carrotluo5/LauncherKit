using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;
using LauncherKit.Core.Bridge;
using Xunit;

namespace LauncherKit.Core.Tests
{
    public sealed class BridgeRpcTests
    {
        private sealed class FakeContext
        {
            public bool IsElevated { get; init; }
        }

        private sealed class StubStructuredException : Exception, IRpcStructuredException
        {
            public StubStructuredException(string code, object data, string message) : base(message)
            {
                ErrorCode = code;
                ErrorData = data;
            }

            public string ErrorCode { get; }
            public object ErrorData { get; }
        }

        private sealed class StubHandler : IBridgeMethodHandler<FakeContext>
        {
            private readonly string _prefix;
            private readonly Func<string, JsonElement?, FakeContext, Task<object>> _handle;

            public StubHandler(string prefix, Func<string, JsonElement?, FakeContext, Task<object>> handle)
            {
                _prefix = prefix;
                _handle = handle;
            }

            public bool CanHandle(string method) => method.StartsWith(_prefix, StringComparison.Ordinal);

            public Task<object> HandleAsync(string method, JsonElement? args, FakeContext ctx) =>
                _handle(method, args, ctx);
        }

        private static readonly JsonSerializerOptions JsonOpts = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true
        };

        [Fact]
        public void ArgReader_ParsesValidValuesAndFiltersInvalidInputs()
        {
            using var doc = JsonDocument.Parse("""
                {
                  "name": "SampleGame",
                  "blank": "   ",
                  "num": 42,
                  "flagTrue": true,
                  "flagFalse": false,
                  "items": ["a", "  ", 123, null, "b"]
                }
                """);
            var root = doc.RootElement;

            Assert.Equal("SampleGame", BridgeArgReader.RequireString(root, "name"));
            Assert.Throws<ArgumentException>(() => BridgeArgReader.RequireString(root, "missing"));
            Assert.Throws<ArgumentException>(() => BridgeArgReader.RequireString(root, "blank"));
            Assert.Throws<ArgumentException>(() => BridgeArgReader.RequireString(root, "num"));

            Assert.Equal("SampleGame", BridgeArgReader.GetString(root, "name"));
            Assert.Null(BridgeArgReader.GetString(root, "num"));
            Assert.Null(BridgeArgReader.GetString(null, "name"));

            Assert.True(BridgeArgReader.GetBool(root, "flagTrue"));
            Assert.False(BridgeArgReader.GetBool(root, "flagFalse"));
            Assert.Null(BridgeArgReader.GetBool(root, "missing"));
            Assert.Null(BridgeArgReader.GetBool(root, "name"));

            Assert.Equal(42, BridgeArgReader.GetInt(root, "num"));
            Assert.Null(BridgeArgReader.GetInt(root, "name"));
            Assert.Null(BridgeArgReader.GetInt(null, "num"));

            Assert.Equal(new[] { "a", "b" }, BridgeArgReader.GetStringList(root, "items"));
            Assert.Empty(BridgeArgReader.GetStringList(root, "name"));
            Assert.Empty(BridgeArgReader.GetStringList(null, "items"));
        }

        [Fact]
        public async Task Processor_HandlesRawJsonStringWrappedJsonAndUnknownMethods()
        {
            var errors = new List<(Exception Ex, string Scope)>();
            var processor = new BridgeRpcProcessor<FakeContext>(
                new FakeContext { IsElevated = true },
                new IBridgeMethodHandler<FakeContext>[]
                {
                    new StubHandler("echo.", (_, args, ctx) => Task.FromResult<object>(new
                    {
                        text = BridgeArgReader.RequireString(args, "text"),
                        elevated = ctx.IsElevated
                    }))
                },
                JsonOpts,
                (ex, scope) => errors.Add((ex, scope)));

            Assert.Null(await processor.ProcessJsonAsync(""));
            Assert.Null(await processor.ProcessJsonAsync("   "));
            Assert.Null(await processor.ProcessJsonAsync("{invalid json"));
            Assert.Null(await processor.ProcessJsonAsync("{\"id\":\"1\"}"));
            Assert.Null(await processor.ProcessJsonAsync("{\"id\":\"1\",\"method\":\"   \"}"));

            var rawResp = await processor.ProcessJsonAsync("{\"id\":\"r1\",\"method\":\"echo.say\",\"params\":{\"text\":\"hi\"}}");
            Assert.NotNull(rawResp);
            Assert.True(rawResp.Ok);
            Assert.Equal("r1", rawResp.Id);
            using (var doc = JsonDocument.Parse(processor.SerializeResponse(rawResp)))
            {
                Assert.Equal("hi", doc.RootElement.GetProperty("data").GetProperty("text").GetString());
                Assert.True(doc.RootElement.GetProperty("data").GetProperty("elevated").GetBoolean());
            }

            var wrappedPayload = JsonSerializer.Serialize("{\"id\":\"r2\",\"method\":\"echo.say\",\"params\":{\"text\":\"wrapped\"}}");
            var wrappedResp = await processor.ProcessJsonAsync(wrappedPayload);
            Assert.NotNull(wrappedResp);
            Assert.True(wrappedResp.Ok);
            Assert.Equal("r2", wrappedResp.Id);

            var unknown = await processor.ProcessJsonAsync("{\"id\":\"42\",\"method\":\"does.notExist\"}");
            Assert.NotNull(unknown);
            Assert.Equal("42", unknown.Id);
            Assert.False(unknown.Ok);
            Assert.Null(unknown.ErrorCode);
            Assert.Contains("Unknown RPC method: does.notExist", unknown.Error);

            Assert.Null(await processor.ProcessJsonAsync("{\"method\":\"does.notExist\"}"));
            Assert.Contains(errors, e => e.Scope == "RPC:does.notExist");

            using var evDoc = JsonDocument.Parse(processor.SerializeEvent("sample.updated", new { count = 3 }));
            Assert.Equal("sample.updated", evDoc.RootElement.GetProperty("event").GetString());
            Assert.Equal(3, evDoc.RootElement.GetProperty("payload").GetProperty("count").GetInt32());
        }

        [Fact]
        public async Task Processor_MapsStructuredExceptionsToErrorCodeAndErrorData()
        {
            var errors = new List<string>();
            var processor = new BridgeRpcProcessor<FakeContext>(
                new FakeContext(),
                new IBridgeMethodHandler<FakeContext>[]
                {
                    new StubHandler("test.", (_, _, _) => throw new StubStructuredException(
                        "MISSING_RESOURCE",
                        new { targetLabel = "Channel B", supportsOnlineUpdate = true },
                        "Resource pack missing"))
                },
                JsonOpts,
                (_, scope) => errors.Add(scope));

            var (response, method) = await processor.ProcessRequestAsync("{\"id\":\"req_7\",\"method\":\"test.missing\"}");
            Assert.Null(method);
            Assert.NotNull(response);
            Assert.Equal("req_7", response.Id);
            Assert.False(response.Ok);
            Assert.Equal("MISSING_RESOURCE", response.ErrorCode);
            Assert.Equal("Resource pack missing", response.Error);
            Assert.Contains("RPC:test.missing", errors);

            using var serialized = JsonDocument.Parse(processor.SerializeResponse(response));
            var errorData = serialized.RootElement.GetProperty("errorData");
            Assert.Equal("Channel B", errorData.GetProperty("targetLabel").GetString());
            Assert.True(errorData.GetProperty("supportsOnlineUpdate").GetBoolean());
        }
    }
}
