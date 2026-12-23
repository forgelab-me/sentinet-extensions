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
        // When the DLL was built, shown in the trace: it says which version the node really runs
        private static readonly string BuildDate = File.GetLastWriteTimeUtc(typeof(DynamicMockComponent).Assembly.Location).ToString("u");

        private MockEngine? _engine;
        private string _problem = "no definition file is configured";

        /// <summary>
        /// Reads the definition file. A file that cannot be read does not stop Sentinet from creating the
        /// component (it would only say that the type "cannot be instantiated"): every request is answered
        /// with a 500, and the reason, which holds a path of the node, goes to its log and to the trace.
        /// </summary>
        /// <param name="configuration">
        /// The path of the definition file, absolute or relative to the Sentinet Node folder.
        /// </param>
        public void ImportConfiguration(string configuration)
        {
            _engine = null;
            if (string.IsNullOrWhiteSpace(configuration))
            {
                _problem = "the configuration must be the path of a definition file";
                return;
            }

            var path = Path.GetFullPath(configuration.Trim(), AppContext.BaseDirectory);
            try
            {
                _engine = new MockEngine(File.ReadAllText(path));
            }
            catch (Exception e)
            {
                _problem = $"cannot load the definition '{path}': {e.Message}";
                Console.Error.WriteLine("DynamicMock: " + _problem);
            }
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
                    context.TraceWriter.WriteMessage("DynamicMock: {0}.", _problem);
                    await Write(context, StatusCodes.Status500InternalServerError,
                        """{"error":"DynamicMock: no definition is loaded, see the log of the node"}""");
                    return MessagePipelineResult.Return;
                }

                var request = context.HttpContext.Request;
                var body = _engine.NeedsBody(request.Method)
                    ? await request.ReadBodyContentAsStringAsync().ConfigureAwait(false)
                    : null;

                var pathAndQuery = context.RequestUri?.PathAndQuery ?? "/";
                var response = _engine.Respond(request.Method, pathAndQuery, DateTimeOffset.UtcNow, body);
                context.TraceWriter.WriteMessage("{0} {1} answers {2}, {3} characters (DLL of {4}).",
                    request.Method, pathAndQuery, response.Status, response.Body.Length, BuildDate);

                await Write(context, response.Status, response.Body);
                return MessagePipelineResult.Return;
            }
            finally
            {
                context.TraceWriter.WriteEnd(traceMark);
            }
        }

        // The way Nevatech recommends, so that Sentinet records the body it sends.
        // Sentinet 7.0.2102 sent no byte with it: "Content-Length mismatch: too few bytes written (0 of N)".
        private static async Task Write(MessagePipelineContext context, int status, string body)
        {
            if (body.Length > 0)
                await context.SetResponseBodyContentAsync(body, MediaTypeNames.Application.Json).ConfigureAwait(false);

            context.StatusCode = status;
        }
    }
}
