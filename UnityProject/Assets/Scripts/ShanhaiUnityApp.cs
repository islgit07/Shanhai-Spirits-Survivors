using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 山海幻灵 Unity 迁移入口。保留俯视幸存者玩法的核心循环。
/// UI 使用 Unity 内置 IMGUI 绘制，不依赖额外包或第三方插件。
/// </summary>
public sealed class ShanhaiUnityApp : MonoBehaviour
{
    private const string Version = "0.0023";
    private const float WorldHalf = 28f;
    private static readonly Color Paper = new(0.985f, 0.985f, 0.975f, 1f);
    private static readonly Color Ink = new(0.08f, 0.08f, 0.075f, 1f);
    private static readonly Color SoftInk = new(0.16f, 0.16f, 0.15f, 1f);

    private enum Screen { Menu, Game, Settings, Pause, Dialogue }
    private static ShanhaiUnityApp _instance;
    private readonly List<Actor> _monsters = new();
    private readonly List<GameObject> _decor = new();
    private readonly Dictionary<string, Sprite> _sprites = new();
    private GameObject _worldRoot;
    private GameObject _player;
    private GameObject _campfire;
    private GameObject _merchant;
    private Transform _monsterRoot;
    private Screen _screen = Screen.Menu;
    private float _hp = 8f;
    private int _souls;
    private int _wave;
    private float _spawnTimer;
    private float _campfirePulse;
    private float _fadeAlpha;
    private float _fadeTarget;
    private float _fadeSpeed = 2f;
    private bool _night;
    private bool _running;
    private GUIStyle _titleStyle;
    private GUIStyle _headingStyle;
    private GUIStyle _bodyStyle;
    private GUIStyle _smallStyle;
    private GUIStyle _buttonStyle;
    private GUIStyle _boxStyle;

    private sealed class Actor
    {
        public GameObject Object;
        public float AttackTimer;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (FindFirstObjectByType<ShanhaiUnityApp>() != null) return;
        _instance = new GameObject("ShanhaiUnityApp").AddComponent<ShanhaiUnityApp>();
    }

    private void Awake()
    {
        if (_instance != null && _instance != this) { Destroy(gameObject); return; }
        _instance = this;
        Application.targetFrameRate = 60;
        BuildCamera();
        ShowMainMenu();
    }

    private void Update()
    {
        _fadeAlpha = Mathf.MoveTowards(_fadeAlpha, _fadeTarget, _fadeSpeed * Time.unscaledDeltaTime);
        if (!_running || _screen != Screen.Game) return;
        MovePlayer();
        UpdateCampfire();
        UpdateMonsters();
        _spawnTimer -= Time.deltaTime;
        if (_night && _spawnTimer <= 0f)
        {
            SpawnMonster();
            _spawnTimer = Mathf.Max(.55f, 1.25f - _wave * .025f);
        }
        if (Input.GetKeyDown(KeyCode.Escape)) TogglePause();
        if (Input.GetKeyDown(KeyCode.E) && Vector2.Distance(_player.transform.position, _campfire.transform.position) < 2.2f)
        {
            _night = !_night;
            if (_night) _wave++;
        }
        if (Input.GetKeyDown(KeyCode.E) && Vector2.Distance(_player.transform.position, _merchant.transform.position) < 2.4f) OpenDialogue();
    }

    private void OnGUI()
    {
        EnsureStyles();
        GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(UnityEngine.Screen.width / 1280f, UnityEngine.Screen.height / 720f, 1f));
        if (_screen == Screen.Menu) DrawMenu();
        else if (_screen == Screen.Settings) { DrawMenu(); DrawSettings(); }
        else if (_screen == Screen.Game) DrawGameHud();
        else if (_screen == Screen.Pause) { DrawGameHud(); DrawPause(); }
        else if (_screen == Screen.Dialogue) { DrawGameHud(); DrawDialogue(); }
        if (_fadeAlpha > .001f)
        {
            Color old = GUI.color;
            GUI.color = new Color(.02f, .02f, .02f, _fadeAlpha);
            GUI.Box(new Rect(0, 0, 1280, 720), GUIContent.none, _boxStyle);
            GUI.color = old;
        }
        GUI.matrix = Matrix4x4.identity;
    }

    private void EnsureStyles()
    {
        if (_titleStyle != null) return;
        _titleStyle = new GUIStyle(GUI.skin.label) { fontSize = 64, alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
        _headingStyle = new GUIStyle(GUI.skin.label) { fontSize = 30, alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
        _bodyStyle = new GUIStyle(GUI.skin.label) { fontSize = 18, alignment = TextAnchor.MiddleCenter, wordWrap = true };
        _smallStyle = new GUIStyle(GUI.skin.label) { fontSize = 14, alignment = TextAnchor.MiddleCenter, wordWrap = true };
        _buttonStyle = new GUIStyle(GUI.skin.button) { fontSize = 20, alignment = TextAnchor.MiddleCenter, padding = new RectOffset(16, 16, 8, 8) };
        _boxStyle = new GUIStyle(GUI.skin.box);
        _titleStyle.normal.textColor = Ink;
        _headingStyle.normal.textColor = Ink;
        _bodyStyle.normal.textColor = SoftInk;
        _smallStyle.normal.textColor = SoftInk;
        _buttonStyle.normal.textColor = Ink;
        _buttonStyle.hover.textColor = Color.white;
        _buttonStyle.active.textColor = Color.white;
        _buttonStyle.normal.background = MakeTexture(new Color(.90f, .90f, .88f, .98f));
        _buttonStyle.hover.background = MakeTexture(new Color(.28f, .28f, .27f, .98f));
        _buttonStyle.active.background = MakeTexture(Ink);
        _boxStyle.normal.background = MakeTexture(Color.clear);
    }

    private Texture2D MakeTexture(Color color)
    {
        var texture = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
        texture.SetPixel(0, 0, color); texture.Apply(); return texture;
    }

    private void DrawMenu()
    {
        GUI.color = Paper; GUI.Box(new Rect(0, 0, 1280, 720), GUIContent.none, _boxStyle);
        GUI.color = Ink; GUI.Box(new Rect(30, 26, 1220, 668), GUIContent.none, _boxStyle);
        GUI.Label(new Rect(0, 128, 1280, 90), "山海幻灵", _titleStyle);
        GUI.Label(new Rect(0, 214, 1280, 30), "INK SURVIVORS  ·  UNITY EDITION", _smallStyle);
        GUI.Label(new Rect(0, 252, 1280, 34), "一张宣纸，一簇篝火，二十夜山海试炼", _bodyStyle);
        if (InkButton(new Rect(565, 330, 150, 50), "开始")) StartCoroutine(BeginRun());
        if (InkButton(new Rect(565, 400, 150, 50), "设置")) _screen = Screen.Settings;
        GUI.Label(new Rect(0, 640, 1280, 28), $"版本 {Version}", _smallStyle);
        GUI.Label(new Rect(0, 675, 1280, 24), "黑白水墨 · 俯视幸存者学习版", _smallStyle);
    }

    private bool InkButton(Rect rect, string text) => GUI.Button(rect, text, _buttonStyle);

    private IEnumerator BeginRun()
    {
        Fade(1f, .35f); yield return new WaitForSecondsRealtime(.36f);
        BuildWorld(); _screen = Screen.Game; _running = true; _night = false; _wave = 0; _souls = 0; _hp = 8f; Fade(0f, .7f);
    }

    private void DrawGameHud()
    {
        GUI.color = new Color(Paper.r, Paper.g, Paper.b, .92f); GUI.Box(new Rect(18, 18, 250, 106), GUIContent.none, _boxStyle);
        GUI.color = Ink; GUI.Label(new Rect(34, 29, 220, 28), $"生命 {_hp:0}/8", _bodyStyle);
        GUI.Label(new Rect(34, 65, 220, 26), _night ? $"黑夜 · 第 {_wave} 波" : "白天 · 安静", _smallStyle);
        GUI.color = new Color(Paper.r, Paper.g, Paper.b, .92f); GUI.Box(new Rect(1082, 18, 180, 46), GUIContent.none, _boxStyle);
        GUI.color = Ink; GUI.Label(new Rect(1090, 27, 164, 28), $"魂魄：{_souls}", _bodyStyle);
        GUI.Label(new Rect(390, 670, 500, 28), "WASD 移动　E 点火 / 对话　ESC 暂停", _smallStyle);
        if (InkButton(new Rect(1110, 78, 130, 42), "暂停")) TogglePause();
        if (InkButton(new Rect(970, 78, 130, 42), "商人")) OpenDialogue();
    }

    private void DrawSettings()
    {
        GUI.color = new Color(Paper.r, Paper.g, Paper.b, .98f); GUI.Box(new Rect(330, 170, 620, 380), GUIContent.none, _boxStyle);
        GUI.color = Ink; GUI.Label(new Rect(330, 205, 620, 58), "设置", _headingStyle);
        GUI.Label(new Rect(390, 300, 500, 82), "黑白水墨模式已开启\n键盘：WASD 移动 · E 交互 · ESC 暂停", _bodyStyle);
        if (InkButton(new Rect(565, 455, 150, 50), "返回")) _screen = Screen.Menu;
    }

    private void DrawPause()
    {
        GUI.color = new Color(Paper.r, Paper.g, Paper.b, .97f); GUI.Box(new Rect(360, 180, 560, 360), GUIContent.none, _boxStyle);
        GUI.color = Ink; GUI.Label(new Rect(360, 215, 560, 60), "静观", _headingStyle);
        GUI.Label(new Rect(360, 285, 560, 32), "墨色未动，山海仍在。", _bodyStyle);
        if (InkButton(new Rect(565, 365, 150, 48), "继续")) TogglePause();
        if (InkButton(new Rect(525, 435, 230, 48), "回到主页")) StartCoroutine(ReturnToMenu());
    }

    private void DrawDialogue()
    {
        GUI.color = new Color(Paper.r, Paper.g, Paper.b, .98f); GUI.Box(new Rect(150, 455, 980, 230), GUIContent.none, _boxStyle);
        GUI.color = Ink; GUI.Label(new Rect(180, 480, 430, 38), "行脚灵商 · 云游子", _headingStyle);
        GUI.Label(new Rect(180, 535, 900, 52), "「白昼未尽，看看今日带来的灵物吧。」", _bodyStyle);
        if (InkButton(new Rect(450, 610, 150, 46), "收下祝福")) CloseDialogue();
        if (InkButton(new Rect(660, 610, 150, 46), "暂且别过")) CloseDialogue();
    }

    private void BuildCamera()
    {
        var camera = Camera.main;
        if (camera == null) { var go = new GameObject("Main Camera"); camera = go.AddComponent<Camera>(); go.AddComponent<AudioListener>(); }
        camera.orthographic = true; camera.orthographicSize = 6.5f; camera.backgroundColor = Paper; camera.transform.position = new Vector3(0, 0, -10);
    }

    private void BuildWorld()
    {
        _worldRoot = new GameObject("InkWorld");
        var ground = Sprite(_worldRoot.transform, Paper, false, 0); ground.transform.localScale = new Vector3(WorldHalf * 2f, WorldHalf * 2f, 1f); ground.name = "PaperGround";
        var frame = Line(_worldRoot.transform, Ink, .08f, 1); frame.loop = true; frame.positionCount = 4;
        frame.SetPositions(new[] { new Vector3(-WorldHalf, -WorldHalf), new Vector3(-WorldHalf, WorldHalf), new Vector3(WorldHalf, WorldHalf), new Vector3(WorldHalf, -WorldHalf) });
        for (int i = 0; i < 42; i++)
        {
            Vector2 p = new(Random.Range(-25f, 25f), Random.Range(-25f, 25f)); if (p.magnitude < 6f) continue;
            var rock = Sprite(_worldRoot.transform, new Color(.60f, .60f, .58f, .76f), true, 2); rock.transform.position = new Vector3(p.x, p.y, 0); rock.transform.localScale = Vector3.one * Random.Range(.5f, 1.15f); _decor.Add(rock.gameObject);
        }
        for (int i = 0; i < 6; i++)
        {
            Vector2 p = new(Random.Range(-22f, 22f), Random.Range(-22f, 22f));
            var wash = Sprite(_worldRoot.transform, new Color(.78f, .84f, .85f, .46f), true, -1); wash.transform.position = new Vector3(p.x, p.y, .1f); wash.transform.localScale = Vector3.one * Random.Range(1.2f, 2.2f); _decor.Add(wash.gameObject);
        }
        _campfire = CreateMarker("Campfire", Vector2.zero, new Color(.12f, .12f, .11f, 1), .62f, 5);
        var halo = Sprite(_campfire.transform, new Color(.98f, .98f, .97f, .70f), true, 4); halo.transform.localScale = Vector3.one * .38f;
        _merchant = CreateMarker("Merchant", new Vector2(2.4f, -.3f), new Color(.45f, .45f, .43f, 1), .48f, 4);
        _player = CreateMarker("Player", new Vector2(0, 1.5f), Ink, .44f, 6);
        var playerCore = Sprite(_player.transform, Paper, true, 7); playerCore.transform.localScale = Vector3.one * .29f;
        var mistLine = Line(_worldRoot.transform, new Color(.15f, .15f, .14f, .10f), .16f, -2); mistLine.positionCount = 6;
        mistLine.SetPositions(new[] { new Vector3(-23, 14), new Vector3(-14, 12), new Vector3(-5, 14), new Vector3(4, 11), new Vector3(14, 13), new Vector3(23, 10) });
        _monsterRoot = new GameObject("Monsters").transform; _monsterRoot.SetParent(_worldRoot.transform);
    }

    private void MovePlayer()
    {
        Vector2 input = new(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical")); if (input.sqrMagnitude > 1f) input.Normalize();
        _player.transform.position += (Vector3)(input * (8f * Time.deltaTime)); Vector3 p = _player.transform.position; p.x = Mathf.Clamp(p.x, -27.4f, 27.4f); p.y = Mathf.Clamp(p.y, -27.4f, 27.4f); _player.transform.position = p;
    }

    private void UpdateCampfire()
    {
        _campfirePulse += Time.deltaTime; _campfire.transform.localScale = Vector3.one * (1f + Mathf.Sin(_campfirePulse * 3.2f) * .06f);
    }

    private void SpawnMonster()
    {
        float angle = Random.value * Mathf.PI * 2f; Vector2 pos = (Vector2)_player.transform.position + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 10f;
        pos.x = Mathf.Clamp(pos.x, -25f, 25f); pos.y = Mathf.Clamp(pos.y, -25f, 25f);
        _monsters.Add(new Actor { Object = CreateMarker("Monster", pos, new Color(.18f, .18f, .17f, 1), .36f, 4) });
        if (_monsters.Count > 128) RemoveMonster(_monsters[0]);
    }

    private void UpdateMonsters()
    {
        for (int i = _monsters.Count - 1; i >= 0; i--)
        {
            Actor actor = _monsters[i]; if (actor.Object == null) { _monsters.RemoveAt(i); continue; }
            Vector2 delta = (Vector2)_player.transform.position - (Vector2)actor.Object.transform.position; actor.Object.transform.position += (Vector3)(delta.normalized * (1.45f * Time.deltaTime)); actor.AttackTimer -= Time.deltaTime;
            if (delta.magnitude < .75f && actor.AttackTimer <= 0f) { _hp = Mathf.Max(0, _hp - 1f); actor.AttackTimer = 1f; if (_hp <= 0f) EndRun(); }
            if (delta.magnitude < 1.1f && Random.value < Time.deltaTime * .35f) { _souls++; RemoveMonster(actor); }
        }
    }

    private void RemoveMonster(Actor actor) { if (actor?.Object != null) Destroy(actor.Object); _monsters.Remove(actor); }
    private void EndRun() { _running = false; StartCoroutine(ReturnToMenu()); }

    private IEnumerator ReturnToMenu()
    {
        Fade(1f, .6f); yield return new WaitForSecondsRealtime(.65f);
        if (_worldRoot != null) Destroy(_worldRoot); _monsters.Clear(); _hp = 8f; _wave = 0; _souls = 0; _night = false; _running = false; _screen = Screen.Menu; Fade(0f, .7f);
    }

    private void TogglePause() { if (_running) _screen = _screen == Screen.Pause ? Screen.Game : Screen.Pause; }
    private void OpenDialogue() { if (_running) _screen = Screen.Dialogue; }
    private void CloseDialogue() { if (_running) _screen = Screen.Game; }
    private void ShowMainMenu() { _running = false; _screen = Screen.Menu; Fade(0f, .5f); }
    private void Fade(float alpha, float duration) { _fadeTarget = alpha; _fadeSpeed = 1f / Mathf.Max(.01f, duration); }

    private GameObject CreateMarker(string name, Vector2 position, Color color, float scale, int order)
    {
        var sprite = Sprite(_worldRoot.transform, color, true, order); sprite.name = name; sprite.transform.position = new Vector3(position.x, position.y, 0); sprite.transform.localScale = Vector3.one * scale; return sprite.gameObject;
    }

    private SpriteRenderer Sprite(Transform parent, Color color, bool circle, int order)
    {
        string key = $"{circle}:{ColorUtility.ToHtmlStringRGBA(color)}";
        if (!_sprites.TryGetValue(key, out Sprite sprite))
        {
            int size = circle ? 64 : 1; var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
            {
                float dx = (x + .5f) / size * 2f - 1f; float dy = (y + .5f) / size * 2f - 1f; float a = circle ? Mathf.Clamp01((1f - Mathf.Sqrt(dx * dx + dy * dy)) * 10f) : 1f; Color pixel = color; pixel.a *= a; texture.SetPixel(x, y, pixel);
            }
            texture.Apply(); sprite = UnityEngine.Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(.5f, .5f), size); _sprites[key] = sprite;
        }
        var go = new GameObject("InkSprite"); go.transform.SetParent(parent, false); var renderer = go.AddComponent<SpriteRenderer>(); renderer.sprite = sprite; renderer.sortingOrder = order; return renderer;
    }

    private LineRenderer Line(Transform parent, Color color, float width, int order)
    {
        var go = new GameObject("InkLine"); go.transform.SetParent(parent, false); var line = go.AddComponent<LineRenderer>(); line.material = new Material(Shader.Find("Sprites/Default")); line.startColor = color; line.endColor = color; line.startWidth = width; line.endWidth = width; line.useWorldSpace = true; line.sortingOrder = order; return line;
    }
}
