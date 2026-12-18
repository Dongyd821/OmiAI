using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace DesktopPet {
public static class ClientSync {
    public static string Home {get {return Environment.GetEnvironmentVariable("CODEX_HOME") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex");}}
    public static Config Read(Config current) {return ReadFrom(Home,current);}
    public static Config ReadFrom(string directory,Config current) {
        string path=Path.Combine(directory,"config.toml");
        if(!File.Exists(path))throw new Exception("Client config.toml was not found. Cannot synchronize.");
        var values=Parse(File.ReadAllLines(path));
        string model=Get(values,"model"),provider=Get(values,"model_provider"),profile=Get(values,"profile");
        if(profile!="") {string value=Get(values,"profiles."+profile+".model");if(value!="")model=value;value=Get(values,"profiles."+profile+".model_provider");if(value!="")provider=value;}
        if(provider=="")provider="openai";
        string prefix="model_providers."+provider+".";
        string endpoint=Get(values,prefix+"base_url"),wire=Get(values,prefix+"wire_api"),envName=Get(values,prefix+"env_key");
        if(endpoint=="" && provider=="openai")endpoint="https://api.openai.com/v1";
        if(model=="" || endpoint=="")throw new Exception("Configure a model and API endpoint in the client first.");
        Api.Url(endpoint);
        if(wire=="")wire="responses";
        if(wire!="responses" && wire!="chat" && wire!="chat_completions")throw new Exception("The client API protocol is not supported.");
        string key="";
        if(envName!="") {key=Environment.GetEnvironmentVariable(envName);if(String.IsNullOrWhiteSpace(key))throw new Exception("The client API-key environment variable is missing. Set it locally and restart Omi.");}
        else {
            string authPath=Path.Combine(directory,"auth.json");
            if(File.Exists(authPath)) {var auth=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(File.ReadAllText(authPath));object value;if(auth!=null && auth.TryGetValue("OPENAI_API_KEY",out value))key=value as string;}
        }
        Uri address=new Uri(endpoint);
        if(String.IsNullOrWhiteSpace(key) && !address.IsLoopback)throw new Exception("No shareable API key found. ChatGPT login credentials cannot be used as an API key. Configure it manually.");
        string effort=Get(values,"model_reasoning_effort");if(profile!="" && Get(values,"profiles."+profile+".model_reasoning_effort")!="")effort=Get(values,"profiles."+profile+".model_reasoning_effort");
        var next=new Config {Endpoint=endpoint,Model=model,WireApi=wire=="responses"?"responses":"chat",ReasoningEffort=effort,SyncClient=true,LocalReferenceVoice=current.LocalReferenceVoice,ChildVoice=current.ChildVoice,VoiceEnabled=current.VoiceEnabled,VoiceName=current.VoiceName,VoiceRate=current.VoiceRate,VoiceVolume=current.VoiceVolume,Topmost=current.Topmost,X=current.X,Y=current.Y,FollowDesktop=current.FollowDesktop,DesktopSessionFile=current.DesktopSessionFile,DesktopThreadTitle=current.DesktopThreadTitle};next.SetKey(key);return next;
    }
    static string Get(Dictionary<string,string> values,string name) {string value;return values.TryGetValue(name,out value)?value:"";}
    static Dictionary<string,string> Parse(string[] lines) {
        var values=new Dictionary<string,string>();string section="";
        foreach(string raw in lines) {
            string line=raw.Trim();if(line.StartsWith("#") || line=="")continue;
            var table=Regex.Match(line,@"^\[([A-Za-z0-9_.-]+)\]\s*(?:#.*)?$");if(table.Success) {section=table.Groups[1].Value+".";continue;}
            if(line.StartsWith("[")) {section="unsupported.";continue;}
            var item=Regex.Match(line,"^([A-Za-z0-9_-]+)\\s*=\\s*(\"(?:[^\"\\\\]|\\\\.)*\"|'[^']*')\\s*(?:#.*)?$");
            if(!item.Success)continue;string value=item.Groups[2].Value;
            value=value[0]=='\''?value.Substring(1,value.Length-2):new JavaScriptSerializer().Deserialize<string>(value);
            values[section+item.Groups[1].Value]=value;
        }
        return values;
    }
}
}

