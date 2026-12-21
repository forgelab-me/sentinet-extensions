using System.Net.Mime;
using Microsoft.AspNetCore.Http;
using Nevatech.Sentinet.Http;
using Nevatech.Sentinet.Processing;

namespace DynamicMock
{
    /// <summary>
    /// A message pipeline component that answers requests from a JSON definition instead of calling a backend.
    /// Must be placed in the Request-Inbound pipeline: it ends the request there with its own response.
    /// </summary>
    public sealed class DynamicMockComponent : IMessageProcessor
    {
        private MockEngine? _engine;

        /// <summary>
        /// Reads the definition file.
        /// </summary>
        /// <param name="configuration">
        /// The path of the definition file, absolute or relative to the Sentinet Node folder.
        /// </param>
        public void ImportConfiguration(string configuration)
        {
            if (string.IsNullOrWhiteSpace(configuration))
                throw new InvalidOperationException("DynamicMock: the configuration must be the path of a definition file.");

            var path = Path.GetFullPath(configuration.Trim(), AppContext.BaseDirectory);
            _engine = new MockEngine(File.ReadAllText(path));
        }

        /// <summary>
        /// Answers the request, and stops it from going any further.
        /// </summary>
        /// <param name="context">The message processing context</param>
        public async Task<MessagePipelineResult> ProcessMessageAsync(MessagePipelineContext context)
        {
            ArgumentNullException.ThrowIfNull(context);

            var traceMark = context.TraceWriter.WriteStart("DYNAMIC-MOCK");
            try
            {
                if (_engine is null)
                {
                    context.TraceWriter.WriteMessage("No definition file is configured, the request goes through.");
                    return MessagePipelineResult.Continue;
                }

                var request = context.HttpContext.Request;
                var body = HttpMethods.IsPost(request.Method) || HttpMethods.IsPut(request.Method)
                    ? await request.ReadBodyContentAsStringAsync().ConfigureAwait(false)
                    : null;

                var pathAndQuery = context.RequestUri?.PathAndQuery ?? "/";
                var response = _engine.Respond(request.Method, pathAndQuery, DateTimeOffset.UtcNow, body);
                context.TraceWriter.WriteMessage("{0} {1} answers {2}.", request.Method, pathAndQuery, response.Status);

                await context.SetBodyContentAsync(response.Body, MediaTypeNames.Application.Json);
                context.StatusCode = response.Status;
                return MessagePipelineResult.Return;
            }
            finally
            {
                context.TraceWriter.WriteEnd(traceMark);
            }
        }
    }
}
