using System.Text.Json;
using System.Text.Json.Nodes;
using System.Drawing.Imaging;
using System.IO.Compression;
using HbrEventEditor;
using HBRGOSakiMod.Core.Story;

string output=Path.GetFullPath(Environment.GetEnvironmentVariable("HBR_DIRECTION_TEST_OUTPUT")??Path.Combine(Path.GetTempPath(),"hbr-direction-tests-"+Guid.NewGuid().ToString("N")));
Directory.CreateDirectory(output);int checks=0;var labels=new List<string>();
void Check(bool value,string label){if(!value)throw new Exception(label);checks++;labels.Add(label);}
void Reject(Action a,string label){try{a();}catch(Exception e)when(e is InvalidOperationException or JsonException or InvalidDataException){Check(true,label);return;}throw new Exception("accepted invalid: "+label);}
JsonNode Node(object v)=>JsonSerializer.SerializeToNode(v,ProjectStore.JsonOptions)!;
ProjectStore Store(string name){string folder=Path.Combine(output,name);Directory.CreateDirectory(folder);return new ProjectStore("",folder,true);}
byte[] Png(Color c,int w=32,int h=32){using var b=new Bitmap(w,h);using(var g=Graphics.FromImage(b))g.Clear(c);using var s=new MemoryStream();b.Save(s,ImageFormat.Png);return s.ToArray();}
var source=Store("source");var dest=Store("destination");
string image=Node(source.ImportAsset("actor.png",Convert.ToBase64String(Png(Color.Blue))))["path"]!.GetValue<string>();
string tile=Node(source.ImportAsset("eye.png",Convert.ToBase64String(Png(Color.Red,3,2))))["path"]!.GetValue<string>();
string ogg=Environment.GetEnvironmentVariable("HBR_DIRECTION_OGG")??throw new Exception("real encoded Ogg fixture required");
string audioPath="res://sounds/story/fixture.ogg";string target=source.ResolveStoryResource(audioPath);Directory.CreateDirectory(Path.GetDirectoryName(target)!);File.Copy(ogg,target,true);
string metadata=ogg+".json";var info=JsonNode.Parse(File.ReadAllText(metadata))!.AsObject();info["path"]=audioPath;
string data=source.ResolveStoryResource("res://data/story_audio.json");Directory.CreateDirectory(Path.GetDirectoryName(data)!);File.WriteAllText(data,new JsonObject{["schemaVersion"]=1,["cues"]=new JsonObject{["TEST_CUE"]=info}}.ToJsonString());
string effects=source.ResolveStoryResource("res://data/story_effects.json");File.WriteAllText(effects,new JsonObject{["schemaVersion"]=1,["effects"]=new JsonObject{["Adventure/LineWork/LineWork"]=new JsonObject{["kind"]="sequence",["frames"]=new JsonArray(image,tile),["fps"]=30,["loop"]=true}}}.ToJsonString());
string visuals=source.ResolveStoryResource("res://data/story_visuals.json");File.WriteAllText(visuals,new JsonObject{["schemaVersion"]=1,["cutinsFramed"]=true,["cutins"]=new JsonObject{["ruka/Default/Anger"]=image},["miniCutins"]=new JsonObject{["ruka/01"]=tile},["cutinFrame"]=tile,["bubbleTalk"]=image,["bubbleAngry"]=image,["bubbleNozzle"]=tile}.ToJsonString());
string face=image[..image.LastIndexOf('.')]+".face.json";
File.WriteAllText(source.ResolveStoryResource(face),new JsonObject{["eyesClosed"]=new JsonObject{["image"]=Path.GetFileName(tile),["x"]=2,["y"]=3},["mouth"]=new JsonArray(Enumerable.Range(0,3).Select(_=>(JsonNode)new JsonObject{["image"]=tile,["x"]=5,["y"]=6}).ToArray())}.ToJsonString());
var story=JsonNode.Parse("""{"schemaVersion":1,"id":"DIRECTION_TEST","title":"演出验证","conditions":{"partyCharacters":[],"acts":[],"oncePerRun":true,"afterEventIds":[]},"presentation":{},"startPage":"INITIAL","pages":[{"id":"INITIAL","lines":[{"kind":"dialogue","speaker":"月歌","text":"验证"}],"choices":[]}]}""")!.AsObject();
story["presentation"]!["background"]=image;var line=story["pages"]![0]!["lines"]![0]!.AsObject();line["characters"]=new JsonArray(new JsonObject{["id"]="RUKA",["image"]=image,["x"]=800,["y"]=900,["height"]=820});line["voice"]="TEST_CUE";
line["direction"]=new JsonArray(new JsonObject{["op"]="bgm",["cue"]="TEST_CUE"},new JsonObject{["op"]="effect",["id"]="LINES",["name"]="Adventure/LineWork/LineWork"},new JsonObject{["op"]="showStill",["image"]=image},new JsonObject{["op"]="cutIn",["character"]="ruka",["expression"]="Anger"},new JsonObject{["op"]="miniCutIn",["character"]="ruka",["index"]=1},new JsonObject{["op"]="bubbleTalkAsync",["target"]="RUKA",["text"]="你好"});
var initialErrors=source.Validate(story.ToJsonString());if(initialErrors.Length>0)throw new Exception(string.Join("\n",initialErrors));Check(true,"typed images/audio/effect/face validate");
var pack=source.ExportPackage(story.ToJsonString());using(var zip=new ZipArchive(new MemoryStream(pack.Data),ZipArchiveMode.Read)){Check(zip.Entries.Any(x=>x.FullName.EndsWith(".ogg")),"only used Ogg is packaged");Check(zip.GetEntry("data/story_audio.json")!=null&&zip.GetEntry("data/story_effects.json")!=null,"typed manifests included");Check(zip.GetEntry("data/story_visuals.json")!=null,"logical cutin/mini/bubble visual closure included");Check(zip.Entries.Any(x=>x.FullName.EndsWith(".face.json")),"adjacent face sidecar included");Check(zip.Entries.Count(x=>x.FullName.EndsWith(".png"))==2,"shared base/face/effect images deduplicated");}
foreach(var solo in new[]{new JsonObject{["op"]="cutIn",["character"]="ruka",["expression"]="Anger"},new JsonObject{["op"]="miniCutIn",["character"]="ruka",["index"]=1,["bubble"]="Shout"}})
{
    var only=story.DeepClone();only["pages"]![0]!["lines"]![0]!["direction"]=new JsonArray(solo);var single=source.ExportPackage(only.ToJsonString());using var singleZip=new ZipArchive(new MemoryStream(single.Data),ZipArchiveMode.Read);using var reader=new StreamReader(singleZip.GetEntry("data/story_visuals.json")!.Open());var visualMap=JsonNode.Parse(reader.ReadToEnd())!;Check(visualMap[solo["op"]!.GetValue<string>()=="cutIn"?"bubbleTalk":"bubbleAngry"]!=null,"standalone cutin/mini keeps its native dialogue bubble closure");
}
var imported=Node(dest.ImportPackage(Convert.ToBase64String(pack.Data)));var importedDoc=imported["document"]!.AsObject();Check(dest.Validate(importedDoc.ToJsonString()).Length==0,"fresh project roundtrip validates full dependency closure");
Check(importedDoc["pages"]![0]!["lines"]![0]!["voice"]!.GetValue<string>()=="TEST_CUE","logical cue preserved across ZIP");
Check(JsonNode.DeepEquals(importedDoc["pages"]![0]!["lines"]![0]!["direction"],line["direction"]),"authored directions survive ZIP without field loss");
Check(File.ReadAllBytes(dest.ResolveStoryAudio("TEST_CUE")).SequenceEqual(File.ReadAllBytes(ogg)),"OGG bytes unchanged after roundtrip");
foreach(string path in new[]{"res://sounds/story/../secret.ogg","res://sounds/story/a.ogg:ads","res://sounds/elsewhere/a.ogg","res://data/other.json","res://images/x.face.json/../a"})Reject(()=>source.ResolveStoryResource(path),"reject resource escape "+path);
var missing=story.DeepClone();missing["pages"]![0]!["lines"]![0]!["voice"]="NO_CUE";Check(source.Validate(missing.ToJsonString()).Any(x=>x.Contains("NO_CUE")),"missing audio cue is a check error");
foreach(var d in new[]{new JsonObject{["op"]="eval",["text"]="x"},new JsonObject{["op"]="wait",["duration"]=-1},new JsonObject{["op"]="scene",["image"]=image}}){var invalid=story.DeepClone();invalid["pages"]![0]!["lines"]![0]!["direction"]=new JsonArray(d);Check(source.Validate(invalid.ToJsonString()).Length>0,"unknown/disallowed/out-of-range instruction rejected");}
// Existing 31A cut-in voice is reused byte-for-byte without decoding or requiring a preexisting cue table.
string existing=source.ResolveStoryResource("res://sounds/thirty_one_a_cutin/EXISTING_VOICE.ogg");Directory.CreateDirectory(Path.GetDirectoryName(existing)!);File.Copy(ogg,existing,true);
var reuse=story.DeepClone();reuse["pages"]![0]!["lines"]![0]!["voice"]="EXISTING_VOICE";
Check(source.StoryAudioInfo("EXISTING_VOICE")!=null&&source.Validate(reuse.ToJsonString()).Length==0,"already bundled 31A voice resolves directly");
var reusePack=source.ExportPackage(reuse.ToJsonString());var reuseImported=Node(dest.ImportPackage(Convert.ToBase64String(reusePack.Data)));Check(dest.Validate(reuseImported["document"]!.ToJsonString()).Length==0,"inferred existing voice becomes self-contained typed cue in package");
using(var zipped=new ZipArchive(new MemoryStream(reusePack.Data),ZipArchiveMode.Read))
using(var removed=new MemoryStream())
{
    using(var outputZip=new ZipArchive(removed,ZipArchiveMode.Create,true))foreach(var entry in zipped.Entries.Where(e=>e.FullName!="data/story_audio.json")){using var input=entry.Open();using var targetStream=outputZip.CreateEntry(entry.FullName).Open();input.CopyTo(targetStream);}
    Reject(()=>dest.ImportPackage(Convert.ToBase64String(removed.ToArray())),"archive missing cue manifest cannot reuse unrelated destination voice table");
}
string originalAudioManifest=File.ReadAllText(data);var wrongAudio=JsonNode.Parse(originalAudioManifest)!;wrongAudio["cues"]!["TEST_CUE"]!["totalSamples"]=44101;File.WriteAllText(data,wrongAudio.ToJsonString());Check(source.Validate(story.ToJsonString()).Any(e=>e.Contains("Vorbis")),"metadata sample length must match actual Ogg granule");File.WriteAllText(data,originalAudioManifest);
var faceSpec=HbrStoryFaceDefinition.Parse(File.ReadAllText(source.ResolveStoryResource(face)));faceSpec.ValidateBounds(image,32,32,_=>(3,2));Check(true,"shared face parser accepts aligned relative and absolute patch paths");
var badFace=new HbrStoryFaceDefinition{EyesClosed=new HbrStoryFacePatch{Image=tile,X=31,Y=31}};Reject(()=>badFace.ValidateBounds(image,32,32,_=>(3,2)),"patch exceeding original image bounds rejected");
var presentation=new HbrStoryPresentation{Background=image};var scene=new HbrStoryResolvedScene(image,new[]{new HbrStoryCharacter{Id="RUKA",Image=image,X=800,Y=900,Height=820}});
var state=HbrStoryDirectionReducer.Apply(HbrStorySceneState.Empty,new HbrStoryDirection{Op="scene"},scene);var goldens=new JsonArray();
foreach(var desc in HbrStoryDirectionCatalog.Descriptors)
{
 var d=new JsonObject{["op"]=desc.Op};foreach(var p in desc.Parameters){if(p.DefaultFrom=="current.scale")continue;if(p.DefaultValue!=null)d[p.Name]=JsonSerializer.SerializeToNode(p.DefaultValue,ProjectStore.JsonOptions);else if(p.Required)d[p.Name]=p.Kind=="integer"?JsonValue.Create(1):JsonValue.Create(p.Name=="target"?"RUKA":p.Name=="cue"?"TEST_CUE":p.Name=="name"?"Adventure/LineWork/LineWork":p.Name=="image"?image:p.Name=="character"?"ruka":p.Name=="id"?"EFFECT":p.Name=="expression"?"Default":"测试");}
 if(desc.Parameters.Any(p=>p.Name=="target"))d["target"]="RUKA";
 var typed=JsonSerializer.Deserialize<HbrStoryDirection>(d.ToJsonString(),ProjectStore.JsonOptions)!;var normal=HbrStoryDirectionReducer.Apply(state,typed,scene);
 goldens.Add(new JsonObject{["direction"]=d,["before"]=Node(state),["scene"]=Node(scene),["after"]=Node(normal)});
 Check(true,"shared reducer fixture "+desc.Op);
}
File.WriteAllText(Path.Combine(output,"reducer-goldens.json"),goldens.ToJsonString(ProjectStore.JsonOptions));File.WriteAllText(Path.Combine(output,"catalog.json"),Node(HbrStoryDirectionCatalog.Descriptors).ToJsonString(ProjectStore.JsonOptions));File.WriteAllText(Path.Combine(output,"presets.json"),new JsonObject{["recallOpening"]=Node(HbrStoryDirectionCatalog.RecallOpening),["recallEnding"]=Node(HbrStoryDirectionCatalog.RecallEnding)}.ToJsonString(ProjectStore.JsonOptions));
Check(HbrStoryDirectionReducer.Plan(state,scene,new HbrStoryLine{Kind="dialogue",Speaker="月歌",Text="",Direction=HbrStoryDirectionCatalog.RecallOpening},presentation).BlockingDuration==3.5,"opening original blocking timeline 3.5 seconds");
Check(HbrStoryDirectionReducer.Plan(state,scene,new HbrStoryLine{Kind="dialogue",Speaker="月歌",Text="",Direction=HbrStoryDirectionCatalog.RecallEnding},presentation).BlockingDuration==4.2,"ending original blocking timeline 4.2 seconds");
// Run the actual loopback server/audio resolver; no WebView or engine is started.
string web=Path.Combine(output,"web");Directory.CreateDirectory(web);File.WriteAllText(Path.Combine(web,"index.html"),"test");
using(var server=new EditorServer(source,web,0))
{
    server.Start();using var client=new HttpClient();
    using var ranged=new HttpRequestMessage(HttpMethod.Get,server.Url+"audio?cue=TEST_CUE");ranged.Headers.Range=new System.Net.Http.Headers.RangeHeaderValue(2,8);
    using var response=await client.SendAsync(ranged);Check((int)response.StatusCode==206&&response.Content.Headers.ContentType?.MediaType=="audio/ogg","audio HTTP MIME and byte range status");
    Check((await response.Content.ReadAsByteArrayAsync()).SequenceEqual(File.ReadAllBytes(ogg)[2..9]),"audio seek byte range exact bytes");
    using var invalid=new HttpRequestMessage(HttpMethod.Get,server.Url+"audio?cue=TEST_CUE");invalid.Headers.TryAddWithoutValidation("Range","bytes=999999999-");using var refused=await client.SendAsync(invalid);Check((int)refused.StatusCode==416,"out of bounds audio range rejected");
    var manifest=await client.GetStringAsync(server.Url+"api/story-manifest?kind=audio");Check(JsonNode.Parse(manifest)!["cues"]!["TEST_CUE"]!=null,"real workspace manifest route");
    using var hostile=await client.GetAsync(server.Url+"story-resource?path="+Uri.EscapeDataString("res://sounds/story/../secret.ogg"));Check((int)hostile.StatusCode==400,"HTTP media traversal rejected");
    using var denied=await client.PostAsync(server.Url+"api/import-library-audio",new StringContent("{}",System.Text.Encoding.UTF8,"application/json"));Check((int)denied.StatusCode==403,"audio mutations retain workspace CSRF token");
}
File.WriteAllText(Path.Combine(output,"backend-directions-report.json"),JsonSerializer.Serialize(new{ok=true,checks,labels,packageBytes=pack.Data.Length},ProjectStore.JsonOptions));Console.WriteLine("PASS "+checks+" direction/backend checks");
