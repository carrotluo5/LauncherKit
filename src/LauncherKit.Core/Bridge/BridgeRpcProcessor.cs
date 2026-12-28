using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace LauncherKit.Core.Bridge
{
    public sealed class BridgeRpcProcessor<TContext>
    {
        private readonly TContext _context;
        private readonly IReadOnlyList<IBridgeMethodHandler<TContext>> _handlers;
        private readonly JsonSerializerOptions _jsonOptions;
        private readonly Action<Exception, string> _logError;

        public BridgeRpcProcessor(
            TContext context,
            IEnumerable<IBridgeMethodHandler<TContext>> handlers,
            JsonSerializerOptions jsonOptions,
            Action<Exception, string> logError = null)
        {
            if (context == null) throw new ArgumentNullException(nameof(context));
            _context = context;
            _handlers = handlers?.ToList() ?? throw new ArgumentNullException(nameof(handlers));
            _jsonOptions = jsonOptions ?? throw new ArgumentNullException(nameof(jsonOptions));
            _logError = logError;
        }

        public async Task<RpcResponse> ProcessJsonAsync(string rawJson)
        {
            var (response, _) = await ProcessRequestAsync(rawJson).ConfigureAwait(false);
            return response;
        }

        public async Task<(RpcResponse Response, string Method)> ProcessRequestAsync(string rawJson)
        {
            RpcRequest req = null;
            try
            {
                var payload = rawJson?.TrimStart();
                if (string.IsNullOrEmpty(payload))
                    return (null, null);

                if (payload[0] == '"')
                    payload = JsonSerializer.Deserialize<string>(payload);

                if (string.IsNullOrWhiteSpace(payload))
                    return (null, null);

                req = JsonSerializer.Deserialize<RpcRequest>(payload, _jsonOptions);
                if (req == null || string.IsNullOrWhiteSpace(req.Method))
                    return (null, null);

                var handler = _handlers.FirstOrDefault(h => h.CanHandle(req.Method));
                if (handler == null)
                    throw new NotSupportedException($"Unknown RPC method: {req.Method}");

                var data = await handler.HandleAsync(req.Method, req.Params, _context).ConfigureAwait(false);
                return (new RpcResponse { Id = req.Id, Ok = true, Data = data }, req.Method);
            }
            catch (Exception ex) when (ex is IRpcStructuredException structured)
            {
                _logError?.Invoke(ex, $"RPC:{req?.Method ?? "unknown"}");
                if (req == null || string.IsNullOrEmpty(req.Id))
                    return (null, null);

                return (new RpcResponse
                {
                    Id = req.Id,
                    Ok = false,
                    Error = ex.Message,
                    ErrorCode = structured.ErrorCode,
                    ErrorData = structured.ErrorData
                }, null);
            }
            catch (Exception ex)
            {
                _logError?.Invoke(ex, $"RPC:{req?.Method ?? "unknown"}");
                if (req == null || string.IsNullOrEmpty(req.Id))
                    return (null, null);

                return (new RpcResponse
                {
                    Id = req.Id,
                    Ok = false,
                    Error = ex.Message
                }, null);
            }
        }

        public string SerializeResponse(RpcResponse response) =>
            JsonSerializer.Serialize(response, _jsonOptions);

        public string SerializeEvent(string eventName, object payload) =>
            JsonSerializer.Serialize(new RpcEvent { Event = eventName, Payload = payload }, _jsonOptions);
    }
}
