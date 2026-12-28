#if UNITY_ANDROID
using System.IO;
using System.Xml;
using UnityEditor.Android;

// Android 11+ package visibility for installed TTS engines. Only edit the generated Gradle copy.
internal sealed class ArkSpeechManifest : IPostGenerateGradleAndroidProject
{
    public int callbackOrder => 101;
    public void OnPostGenerateGradleAndroidProject(string project)
    {
        const string ns="http://schemas.android.com/apk/res/android";
        const string actionName="android.intent.action.TTS_SERVICE";
        var file=Path.Combine(project,"src","main","AndroidManifest.xml");
        var xml=new XmlDocument();
        xml.Load(file);
        var root=xml.DocumentElement;
        foreach(XmlElement element in root.SelectNodes("queries/intent/action"))
            if(element.GetAttribute("name",ns)==actionName)return;
        var queries=root.SelectSingleNode("queries") ?? root.AppendChild(xml.CreateElement("queries"));
        var intent=queries.AppendChild(xml.CreateElement("intent"));
        var action=xml.CreateElement("action");
        var name=xml.CreateAttribute("android","name",ns);
        name.Value=actionName;
        action.Attributes.Append(name);
        intent.AppendChild(action);
        xml.Save(file);
    }
}
#endif
