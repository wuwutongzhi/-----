using DetailTarget = WWChat.Editor.ChatEditorWindow.DetailTarget;
using LeftTab = WWChat.Editor.ChatEditorWindow.LeftTab;

namespace WWChat.Editor
{
    // The window backs this interface with its serialized selection fields.
    internal interface IChatEditorSelection
    {
        ChatDatabase Database { get; }
        LeftTab LeftTab { get; set; }
        ChatChannel Channel { get; set; }
        ChatContact Contact { get; set; }
        ChatStamp Stamp { get; set; }
        ChatThread Thread { get; set; }
        ChatReaction Reaction { get; set; }
        string BlockId { get; set; }
        string MessageId { get; set; }
        int ChoiceIndex { get; set; }
        int RouteIndex { get; set; }
        DetailTarget Target { get; set; }
    }
}
