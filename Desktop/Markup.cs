using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.XamlTypeInfo;

// Code-only WinUI apps need the same framework metadata provider as generated App.xaml.
sealed partial class Assistant : IXamlMetadataProvider
{
    readonly Lazy<XamlControlsXamlMetaDataProvider> metadata = new();
    public IXamlType GetXamlType(Type type) => metadata.Value.GetXamlType(type);
    public IXamlType GetXamlType(string name) => metadata.Value.GetXamlType(name);
    public XmlnsDefinition[] GetXmlnsDefinitions() => metadata.Value.GetXmlnsDefinitions();
}
