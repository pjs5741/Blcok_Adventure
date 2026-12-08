using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace BlockAdventure.Tests
{
    public partial class PivotLayoutTests
    {
        [UnityTest]
        public IEnumerator TwoRealClientsExecuteEveryPatternThroughServer()
        {
            string role = Environment.GetEnvironmentVariable("BLOCK_COOP_ROLE");
            if (string.IsNullOrEmpty(role)) Assert.Ignore("Run two Unity processes with BLOCK_COOP_ROLE=host/guest.");
            bool host = role == "host";
            string folder = Environment.GetEnvironmentVariable("BLOCK_COOP_OUTPUT") ?? Application.temporaryCachePath;
            Directory.CreateDirectory(folder);
            var records = new List<string>();
            var client = CoopClient.GetOrCreate();
            bool started = false, joined = false, canAdvance = false, nodeReceived = false;
            client.OnHello += _ => { if (host) client.CreateRoom(); };
            client.OnLobby += rooms => { if (!host && !joined && rooms.Length > 0) { joined = true; client.JoinRoom(rooms[0].id); } };
            client.OnRoomJoined += (id, isHost, index) => { CoopSession.PlayerId = index; client.SetReady(true); };
            client.OnRoomUpdate += state => { if (host && state.hostReady && state.guestReady) client.StartGame(); };
            client.OnGameStart += data => { CoopSession.Active = true; CoopSession.PlayerId = data.playerIndex; CoopSession.Seed = data.seed; started = true; };
            client.OnAdvanceReady += () => canAdvance = true;
            client.OnGoNode += (id,hp,maxHp,seed) => { CoopSession.MonsterHp=hp; CoopSession.MonsterMaxHp=maxHp; CoopSession.MonsterSeed=seed; nodeReceived=true; };
            CoopClient.ResolveData lastResolve = null;
            CoopClient.PatternCompleteData lastComplete = null;
            client.OnResolve += r => lastResolve = r;
            client.OnPatternComplete += r => lastComplete = r;
            var manager = GameManager.Instance;
            var battle = Object.FindFirstObjectByType<BattleManager>(FindObjectsInactive.Include);
            battle.currentMonster = _monster; battle.player = _player; manager.battleManager = battle;
            var spawner = Object.FindFirstObjectByType<BlockSpawner>(FindObjectsInactive.Include);
            _grid.spawner = spawner; spawner.myGrid = _grid;
            _grid.enabled=false; _grid.enabled=true;
            Run.mapState = null; // 테스트가 노드/패턴을 지정하며 게임 전투 코드는 그대로 사용한다.
            CoopSession.TutorialShown = true;
            var target = new RenderTexture(960,600,24);
            var pixels = new Texture2D(960,600,TextureFormat.RGB24,false);
            _camera.targetTexture = target; _camera.aspect = 1.6f;
            int videoFrame=0;
            float lastCapture=-1;
            string currentCase="lobby";
            CoopBattleController controller=null;
            GameObject owner=null, canvasObject=null;
            void CaptureFrame()
            {
                if (currentCase != "Pivot" || Time.realtimeSinceStartup-lastCapture < 1f/15f) return;
                lastCapture=Time.realtimeSinceStartup;
                var active=RenderTexture.active;
                _camera.Render(); RenderTexture.active=target;
                pixels.ReadPixels(new Rect(0,0,960,600),0,0); pixels.Apply();
                File.WriteAllBytes(Path.Combine(folder,$"pivot-{videoFrame++:D5}.jpg"),pixels.EncodeToJPG(90));
                RenderTexture.active=active;
            }
            IEnumerator Until(Func<bool> condition, string label, float timeout=60f)
            {
                float deadline=Time.realtimeSinceStartup+timeout;
                while(!condition() && Time.realtimeSinceStartup<deadline)
                {
                    controller?.UpdateGrid();
                    CaptureFrame();
                    yield return null;
                }
                Assert.That(condition(),Is.True,role+": "+currentCase+" "+label);
            }
            bool done=false;
            IEnumerator Sync() { yield return controller.SynchronizeTurn(); done=true; }
            void Populate()
            {
                for(int x=0;x<_grid.data.width;x++) for(int y=0;y<_grid.data.height;y++)
                    if(_grid.data.gridArray[x,y]!=null) Object.Destroy(_grid.data.gridArray[x,y].gameObject);
                _grid.data = new GridData(11,21);
                for(int x=0;x<11;x++) for(int y=0;y<(host?3:4);y++)
                {
                    if((x+y)%4==0) continue;
                    int color=(x+y)%5+1;
                    var cell=spawner.SpawnStaticBlock(x,y,color,BlockColors.Get(color));
                    cell.transform.SetParent(_grid.transform);
                    _grid.data.gridArray[x,y]=cell.transform;
                }
            }
            try
            {
                client.Connect(Environment.GetEnvironmentVariable("BLOCK_COOP_URL") ?? "ws://127.0.0.1:18890/ws/coop");
                yield return Until(()=>started,"lobby/start");
                string[] cases={"RowAttack","ConvertBlocks","Blind","GravityShift","GravityShiftRight","Pivot","SelfCleanse","Dispel","Freeze","TimeBomb","Devour","Shield","Guardian","Enrage"};
                for(int index=0;index<cases.Length;index++)
                {
                    currentCase=cases[index];
                    string intent=currentCase=="Shield"||currentCase=="Guardian"?"Pivot":currentCase=="Enrage"?"RowAttack":currentCase;
                    canAdvance=false; nodeReceived=false;
                    client.SendNodeDone();
                    yield return Until(()=>canAdvance,"both nodeDone");
                    if(host) client.MapSelect(index+1,true,currentCase=="Enrage"?100:3200,1,1,new[]{intent});
                    yield return Until(()=>nodeReceived,"goNode");
                    Populate();
                    var type=currentCase=="Devour"?NodeType.Battle:currentCase=="GravityShift"||currentCase=="GravityShiftRight"||currentCase=="Freeze"||currentCase=="Dispel"||currentCase=="SelfCleanse"?NodeType.Elite:NodeType.Boss;
                    _monster.gameObject.SetActive(true);
                    _monster.SetProfile(MonsterRegistry.GetForNode(type,1)); _monster.Init();
                    _monster.SetMaxHp(CoopSession.MonsterMaxHp);
                    Run.stats.shieldStacks=0; Run.stats.buffAttack=0;
                    _monster.CleanseSelf();
                    if(currentCase=="SelfCleanse") { _monster.ApplyPoison(3); _monster.ApplyBurn(2); }
                    if(currentCase=="RowAttack") { _monster.ApplyPoison(3); _monster.ApplyBurn(8); }
                    if(currentCase=="Dispel") Run.stats.buffAttack=5;
                    if(currentCase=="Shield") Run.stats.shieldStacks=host ? 12 : 17;
                    if(currentCase=="Guardian" && host) _monster.AddAttackDelay(1);
                    owner=new GameObject("NetworkTestOwner");
                    canvasObject=new GameObject("NetworkTestCanvas",typeof(Canvas),typeof(CanvasScaler));
                    var canvas=canvasObject.GetComponent<Canvas>(); canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=_camera;canvas.planeDistance=1;canvas.sortingOrder=20000;
                    UIScale.Configure(canvasObject.GetComponent<CanvasScaler>());
                    var title=UIBuilder.Text(canvasObject.transform,"Case",role+" · "+currentCase,32,Color.white,TextAnchor.UpperCenter);
                    UIBuilder.SetAnchors(title.rectTransform,new Vector2(.1f,.9f),new Vector2(.85f,.99f));
                    controller=new CoopBattleController(spawner,_grid,battle); controller.Initialize(canvas,owner);
                    yield return null;
                    Object.FindFirstObjectByType<Background>().ResizeAndReposition();
                    Vector3 cameraHome=_camera.transform.position,playerHome=_player.transform.position,bossHome=_monster.transform.position;
                    // 양쪽 방패가 각각 한 턴씩 미루므로 Shield는 3턴째 회전, 6턴째 복구된다.
                    int lastTurn=currentCase=="Pivot"?7:currentCase=="Shield"?6:currentCase=="Guardian"?5:currentCase=="Enrage"?2:4;
                    for(int turn=1;turn<=lastTurn;turn++)
                    {
                        title.text=role+" · "+currentCase+" · turn "+turn;
                        GameEvents.RaiseTurnStart();
                        yield return Until(()=>!_grid.IsBusy,"turn-start effects");
                        if(currentCase=="Pivot" && (turn==4||turn==7))
                        {
                            Assert.That(_grid.data.width,Is.EqualTo(11));
                            AssertPosition(_camera.transform.position,cameraHome,"network restored camera");
                            AssertPosition(_player.transform.position,playerHome,"network restored player");
                            AssertPosition(_monster.transform.position,bossHome,"network restored boss");
                        }
                        // 실제 상대는 다른 프로세스. 번갈아 입력을 늦춰 먼저 끝나는 플레이어가 바뀐다.
                        float delay=(host==(turn%2==0))?.35f:.05f;
                        float until=Time.realtimeSinceStartup+delay;
                        yield return Until(()=>Time.realtimeSinceStartup>=until,"input delay");
                        _grid.CoopLastAttackDmg=turn==lastTurn?2000:currentCase=="Enrage"?30:0;
                        done=false; lastResolve=null; lastComplete=null;
                        _grid.StartCoroutine(Sync());
                        yield return Until(()=>done,"synchronized turn");
                        yield return null;
                        AssertPosition(GameObject.Find("CoopBuddy").transform.position - _player.transform.position,
                            new Vector3(-3.5f,0.8f,0f),"cooperative avatars keep their spacing");
                        Assert.That(controller.Failed,Is.False);
                        Assert.That(lastResolve,Is.Not.Null);
                        Assert.That(lastResolve.turnId,Is.EqualTo(turn));
                        Assert.That(_monster.CurrentHp,Is.EqualTo(lastComplete?.monsterHp ?? lastResolve.monsterHp));
                        if (index == 0 && turn == 1)
                        {
                            const string hostMessage = "방장: <b>왼쪽 줄</b> 먼저!";
                            const string guestMessage = "참가자: \"좋아\" 오른쪽은 내가 볼게";
                            var chat = Object.FindFirstObjectByType<CoopBattleChat>();
                            Assert.That(chat, Is.Not.Null);
                            var toggle = chat.GetComponentsInChildren<Button>(true).First(button => button.name == "ChatToggle");
                            var send = chat.GetComponentsInChildren<Button>(true).First(button => button.name == "ChatSend");
                            var messages = chat.GetComponentsInChildren<Text>(true).First(label => label.name == "Messages");
                            toggle.onClick.Invoke();
                            Assert.That(CoopBattleChat.BlocksGameplayInput, Is.True);
                            chat.GetComponentInChildren<InputField>().text = host ? hostMessage : guestMessage;
                            send.onClick.Invoke();
                            yield return null;
                            Assert.That(CoopBattleChat.BlocksGameplayInput, Is.False);
                            toggle.onClick.Invoke();
                            yield return Until(() => messages.text.Contains(hostMessage) && messages.text.Contains(guestMessage),
                                "both battle chat messages reached the display");
                            Assert.That(messages.supportRichText, Is.False);
                            chat.OnChatCancelled();
                        }
                        if(turn<lastTurn)
                        {
                            Assert.That(lastComplete,Is.Not.Null);
                            var panel=(RectTransform)canvasObject.transform.Find("CoopPartnerPanel");
                            Assert.That(panel.anchorMax.x-panel.anchorMin.x,Is.EqualTo(.055f*lastComplete.partnerGridWidth/11f).Within(.0001f));
                            Assert.That(lastComplete.partnerGrid.Length,Is.EqualTo(lastComplete.partnerGridWidth*lastComplete.partnerGridHeight));
                        }
                        if(turn==1)
                        {
                            if(currentCase=="Pivot") { Assert.That(_grid.data.width,Is.EqualTo(21)); Assert.That(lastComplete.partnerGridWidth,Is.EqualTo(21)); }
                            if (currentCase == "RowAttack")
                            {
                                Assert.That(lastResolve.monsterHp, Is.EqualTo(CoopSession.MonsterMaxHp - 6));
                                Assert.That(lastComplete.monsterHp, Is.EqualTo(lastResolve.monsterHp - 16));
                                Assert.That(_monster.PrepareStatusDamage(DamageKind.Poison).Amount, Is.EqualTo(2));
                                Assert.That(_monster.PrepareStatusDamage(DamageKind.Burn).Amount, Is.Zero);
                            }
                            if(currentCase=="RowAttack"||currentCase=="ConvertBlocks")
                                Assert.That(_grid.GetComponentsInChildren<BlockColor>().Any(c=>c.colorID==99),Is.True);
                            if(currentCase=="GravityShift"||currentCase=="GravityShiftRight")
                            {
                                bool left=currentCase=="GravityShift";
                                for(int y=0;y<_grid.data.height;y++)
                                {
                                    bool gap=false;
                                    for(int n=0;n<_grid.data.width;n++)
                                    {
                                        int x=left?n:_grid.data.width-1-n;
                                        if(_grid.data.gridArray[x,y]==null) gap=true;
                                        else Assert.That(gap,Is.False,"gravity must pack each row toward its target edge");
                                    }
                                }
                            }
                            if(currentCase=="Blind") Assert.That(_grid.IsBlind,Is.True);
                            if(currentCase=="Freeze") Assert.That(_grid.GetComponentsInChildren<BlockColor>().Any(c=>c.IsFrozen),Is.True);
                            if(currentCase=="TimeBomb") Assert.That(_grid.GetComponentsInChildren<BlockColor>().Any(c=>c.colorID==97),Is.True);
                            if(currentCase=="SelfCleanse") Assert.That(_monster.HasDoT,Is.False);
                            if(currentCase=="Dispel") Assert.That(Run.stats.buffAttack,Is.Zero);
                            if(currentCase=="Devour") Assert.That(_monster.CurrentDevourRadius,Is.GreaterThan(Tuning.DevourRadius));
                            if(currentCase=="Shield")
                            {
                                Assert.That(lastResolve.intent,Is.EqualTo("None"));
                                Assert.That(lastResolve.shieldSpent,Is.EqualTo(10));
                                Assert.That(lastResolve.partnerShieldSpent,Is.EqualTo(10));
                                Assert.That(lastResolve.attackCountdown,Is.EqualTo(2));
                                Assert.That(Run.stats.shieldStacks,Is.EqualTo(host ? 2 : 7));
                            }
                            if(currentCase=="Guardian") Assert.That(lastResolve.intent,Is.EqualTo("None"));
                            if(currentCase=="Enrage") Assert.That(_monster.IsEnraged,Is.True);
                        }
                        records.Add(JsonUtility.ToJson(new ScenarioRecord { role=role, pattern=currentCase, turn=turn, hp=_monster.CurrentHp,
                            intent=lastResolve.intent, seed=lastResolve.intentSeed,width=_grid.data.width,height=_grid.data.height,
                            radius=_monster.CurrentDevourRadius,scale=_monster.transform.localScale.x,ended=controller.Ended }));
                        File.WriteAllLines(Path.Combine(folder,"turns.jsonl"),records);
                        GameEvents.RaiseTurnEnd();
                    }
                    Assert.That(controller.Ended,Is.True);
                    Assert.That(controller.EndNodeId,Is.EqualTo(index+1));
                    yield return Until(()=>!_monster.IsDeathPlaying,"death animation");
                    controller.Dispose();controller=null;
                    Object.Destroy(owner);Object.Destroy(canvasObject);Object.Destroy(GameObject.Find("CoopBuddy"));
                    yield return null;
                }
                canAdvance=false;
                client.SendNodeDone();
                yield return Until(()=>canAdvance,"both clients completed the final battle");
                CoopSession.Reset();
                File.WriteAllText(Path.Combine(folder,"PASS.txt"),"14 scenarios completed with a real peer and Spring WebSocket server.\n");
            }
            finally
            {
                controller?.Dispose(); CoopSession.Reset(); client.Disconnect(); Object.Destroy(client.gameObject);
                if (_camera != null) _camera.targetTexture=null;
                target.Release();Object.Destroy(target);Object.Destroy(pixels);
                if(owner!=null) Object.Destroy(owner); if(canvasObject!=null) Object.Destroy(canvasObject);
            }
        }
        [Serializable] public class ScenarioRecord { public string role,pattern,intent;public int turn,seed,width,height;public float hp,radius,scale;public bool ended; }
    }
}
