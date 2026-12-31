#pragma warning disable BL0006 // The render tree frames are the only way to read what a page shows without a browser.
using System.Text;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.RenderTree;
using Microsoft.Extensions.Logging;
using MudBlazor;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>Renders components and keeps them alive, as a circuit does, with no browser: a test reads what they show and works their buttons and inputs.</summary>
internal abstract class LiveRenderer(IServiceProvider services, ILoggerFactory loggers) : Renderer(services, loggers)
{
    public override Dispatcher Dispatcher { get; } = Dispatcher.CreateDefault();

    public List<Exception> Errors { get; } = [];

    /// <summary>The selects the last <see cref="Write"/> met, by their <c>data-field</c>.</summary>
    public Dictionary<string, MudSelect<string>> Selects { get; } = [];

    /// <summary>
    /// Writes the component's current tree as HTML, down through its child components; remembers each data-command button's click
    /// handler, each data-field input's input handler and each data-field select.
    /// </summary>
    public void Write(StringBuilder html, int componentId, Dictionary<string, ulong> handlers, Dictionary<string, ulong> inputs)
    {
        if (componentId is 0)
        {
            Selects.Clear();
        }

        ArrayRange<RenderTreeFrame> range = GetCurrentRenderTreeFrames(componentId);
        WriteFrames(html, range.Array, 0, range.Count, handlers, inputs);
    }

    protected override void HandleException(Exception exception) => Errors.Add(exception);

    protected override Task UpdateDisplayAsync(in RenderBatch renderBatch) => Task.CompletedTask;

    private void WriteFrames(
        StringBuilder html, RenderTreeFrame[] frames, int start, int end, Dictionary<string, ulong> handlers, Dictionary<string, ulong> inputs)
    {
        int at = start;
        while (at < end)
        {
            RenderTreeFrame frame = frames[at];
            switch (frame.FrameType)
            {
                case RenderTreeFrameType.Element:
                    int stop = at + frame.ElementSubtreeLength;
                    int child = at + 1;
                    string? command = null;
                    string? field = null;
                    string? obis = null;
                    ulong click = 0;
                    ulong input = 0;
                    html.Append('<').Append(frame.ElementName);
                    for (; child < stop && frames[child].FrameType == RenderTreeFrameType.Attribute; child++)
                    {
                        RenderTreeFrame attribute = frames[child];
                        if (attribute.AttributeName == "data-command")
                        {
                            command = attribute.AttributeValue?.ToString();
                        }

                        // A tree item goes by its object: "select:{obis}:{class}".
                        if (attribute.AttributeName == "data-obis")
                        {
                            obis = attribute.AttributeValue?.ToString();
                        }

                        if (attribute.AttributeName == "data-class" && obis is not null)
                        {
                            command = $"select:{obis}:{attribute.AttributeValue}";
                        }

                        if (attribute.AttributeName == "data-field")
                        {
                            field = attribute.AttributeValue?.ToString();
                        }

                        if (attribute.AttributeName == "onclick")
                        {
                            click = attribute.AttributeEventHandlerId;
                        }

                        if (attribute.AttributeName is "oninput" or "onchange" && input == 0)
                        {
                            input = attribute.AttributeEventHandlerId;
                        }

                        if (attribute.AttributeValue is string or bool or int)
                        {
                            html.Append(' ').Append(attribute.AttributeName).Append("=\"").Append(attribute.AttributeValue).Append('"');
                        }
                    }

                    if (command is not null && click != 0)
                    {
                        handlers[command] = click;
                    }

                    if (field is not null && input != 0)
                    {
                        inputs[field] = input;
                    }

                    html.Append('>');
                    WriteFrames(html, frames, child, stop, handlers, inputs);
                    html.Append("</").Append(frame.ElementName).Append('>');
                    at = stop;
                    break;
                case RenderTreeFrameType.Text:
                    html.Append(frame.TextContent);
                    at++;
                    break;
                case RenderTreeFrameType.Markup:
                    html.Append(frame.MarkupContent);
                    at++;
                    break;
                case RenderTreeFrameType.Component:
                    if (frame.Component is MudSelect<string> select && select.UserAttributes.GetValueOrDefault("data-field") is string selectField)
                    {
                        Selects[selectField] = select;
                    }

                    Write(html, frame.ComponentId, handlers, inputs);
                    at += frame.ComponentSubtreeLength;
                    break;
                default:
                    at++;
                    break;
            }
        }
    }
}
