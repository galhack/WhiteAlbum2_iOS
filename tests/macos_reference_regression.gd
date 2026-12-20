# SPDX-License-Identifier: Apache-2.0
# Isolate project.godot config/name and pass
# -- --resources <main> --language zh-Hans --start-script 1001.
extends SceneTree

var game: Control

func _initialize() -> void:
    DisplayServer.window_set_flag(DisplayServer.WINDOW_FLAG_NO_FOCUS, true)
    DisplayServer.window_set_flag(DisplayServer.WINDOW_FLAG_BORDERLESS, true)
    DisplayServer.window_set_position(Vector2i(-5000, 90))
    run.call_deferred()

func frames(n: int = 2) -> void:
    for _i in n:
        if paused and is_instance_valid(current_scene):
            current_scene.notification(MainLoop.NOTIFICATION_APPLICATION_FOCUS_IN)
        await process_frame

func key(code: Key) -> void:
    for down in [true, false]:
        var k := InputEventKey.new()
        k.pressed = down
        k.keycode = code
        root.push_input(k, true)
        await frames()

func click(button: Control, sound: AudioStreamPlayer = null) -> void:
    for down in [true, false]:
        var m := InputEventMouseButton.new()
        m.position = button.get_global_rect().get_center()
        m.global_position = m.position
        m.button_index = MOUSE_BUTTON_LEFT
        m.pressed = down
        root.push_input(m, true)
        # A full catalog refresh can take longer than the 113 ms sample.
        if down and sound != null and not check(sound.playing, "Missing click on " + str(button.name)): return
        await frames()

func check(ok: bool, reason: String) -> bool:
    if not ok:
        push_error("WA2_REFERENCE " + reason)
        quit(1)
    return ok

func jump(menu: Control, search: String, expected: String) -> bool:
    var original_window := root.get_window_id()
    var windows := DisplayServer.get_window_list()
    for i in 900:
        if menu.get("ReadyToBrowse"): break
        OS.delay_msec(2)
        await frames(1)
    if not check(menu.get("ReadyToBrowse"), "Cannot load story catalog"): return false
    var query = menu.find_child("Search", true, false)
    query.text = search
    query.text_changed.emit(search)
    await frames()
    if not check(menu.get("SelectedKey") == expected, "Unexpected target for " + search): return false
    await click(menu.find_child("PlayReference", true, false))
    for n in 2600:
        if current_scene.has_method("GetPortDiagnostics") and current_scene.get("ReferenceReached"): break
        await frames(1)
    if not check(current_scene.has_method("GetPortDiagnostics") and current_scene.get("ReferenceReached"), "Target did not open in this instance"): return false
    var info = current_scene.call("GetPortDiagnostics")
    var actual = "%s:%d:%d" % [info.script, current_scene.get("CurMessageIdx"), info.position]
    if not check(actual == expected and info.ui == "AdvMain" and info.dialogue_state == "WAIT_CLICK", "Unexpected dialogue " + actual): return false
    if not check(current_scene.get_window().get_window_id() == original_window and windows == DisplayServer.get_window_list(), "Window changed while jumping"): return false
    return check(current_scene.get("SavPath").begins_with("user://reference/saves/"), "Playback used a normal profile")

# Rapid typing must not let the old fallback replace a new literal result.
func check_search(menu: Control) -> bool:
    var field: LineEdit = menu.find_child("Search", true, false)
    var replay: Button = menu.find_child("PlayReference", true, false)
    field.text = "雪菜，我有话想对你说"
    field.text_changed.emit(field.text)
    if not check(replay.disabled and menu.get("SelectedKey") == "", "Stale jump while waiting for a suggestion"): return false
    await frames(2)
    field.text = "2004:86"
    field.text_changed.emit(field.text)
    var until := Time.get_ticks_msec() + 350
    while Time.get_ticks_msec() < until:
        OS.delay_msec(3)
        await frames(1)
    if not check(menu.get("SelectedKey") == "2004:83:20944", "Suggestion replaced literal ID"): return false
    await click(menu.find_child("Route8", true, false))
    field.text = "雪菜，我有话想对你说"
    field.text_changed.emit(field.text)
    until = Time.get_ticks_msec() + 3000
    while menu.get("SelectedKey") == "" and Time.get_ticks_msec() < until:
        OS.delay_msec(3)
        await frames(1)
    if not check(menu.get("SelectedKey") == "3103:275:61828", "Wrong cross-line suggestion"): return false
    if not check(not menu.find_child("Scene1", true, false).visible, "Suggestion escaped its route"): return false
    await click(menu.find_child("Route0", true, false))
    return true

func run() -> void:
    if not check(OS.get_user_data_dir().get_file().begins_with("wa2-test-"), "Use an isolated test profile"): return
    var launcher = load("res://scene/Launcher.tscn").instantiate()
    root.add_child(launcher)
    current_scene = launcher
    await frames(48)
    if not check(current_scene == launcher, "Run without --play"): return
    await click(launcher.get_node("Home/Reference"))
    for n in 30:
        if launcher.has_node("ReferenceMenu"): break
        await process_frame
    var initial = launcher.get_node("ReferenceMenu")
    var piano := launcher.get_node("MenuPiano") as AudioStreamPlayer
    if not check(piano.playing, "Menu music stopped before playback"): return
    if not await jump(initial, "2004:86", "2004:83:20944"): return
    if not check(not piano.playing and piano.stream == null, "Launcher music overlapped the game"): return
    await key(KEY_ESCAPE)
    await click(current_scene.find_child("EndReference", true, false))
    if not check(current_scene == launcher and launcher.get_node("Home/Play").is_visible_in_tree(), "Did not return to launcher"): return
    if not check(piano.playing, "Music did not restart on returning to the launcher"): return
    await click(launcher.get_node("Home/Play"))
    await frames(48)
    game = current_scene
    if not check(game != launcher, "Game did not launch"): return
    for i in 3600:
        var state = game.call("GetPortDiagnostics")
        if state.dialogue_state == "WAIT_CLICK" and not state.wait and not state.animation_wait: break
        if i % 120 == 0 and game.get("VideoPlayer").get("IsPlaying"):
            game.call("OnVideoFinished")
        await frames(1)
    var before = game.call("GetPortDiagnostics")
    var saves: String = game.get("SavPath")
    var digest = FileAccess.get_sha256(saves + "sys.sav")
    await key(KEY_ESCAPE)
    var pause = game.find_child("RemotePauseMenu", true, false)
    var entry = pause.find_child("Reference", true, false)
    if not check(entry != null and entry.is_visible_in_tree(), "Missing reference saves in pause"): return
    var sound := game.get_node_or_null("MenuClick") as AudioStreamPlayer
    if not check(sound != null and sound.bus == &"SE" and not sound.playing, "Pause menu needs a separate SE player"): return
    await click(entry, sound)
    var menu = game.find_child("ReferenceMenu", true, false)
    if not check(menu != null and menu.is_visible_in_tree(), "Reference menu was not opened"): return
    for i in 600:
        if menu.get("ReadyToBrowse"): break
        OS.delay_msec(3)
        await frames(1)
    if not check(menu.get("ReadyToBrowse"), "Reference index never became ready"): return
    var query: LineEdit = menu.find_child("Search", true, false)
    sound.stop()
    await click(menu.find_child("Route2", true, false), sound)
    await click(query)
    query.text = "2004:86"
    query.text_changed.emit(query.text)
    await frames(12)
    if not check(menu.get("SelectedKey") == "2004:83:20944", "Wrong route or line offset"): return
    await click(menu.find_child("NextLine", true, false))
    if not check(menu.get("SelectedKey").begins_with("2004:84:"), "Next line is incorrect"): return
    await click(menu.find_child("PreviousLine", true, false))
    if not check(menu.get("SelectedKey") == "2004:83:20944", "Previous line is incorrect"): return
    query.text = "2004:43"
    query.text_changed.emit(query.text)
    await frames(12)
    if not check(menu.get("SelectedKey") == "" and menu.find_child("PlayReference", true, false).disabled, "Choice offered as dialogue"): return
    query.text = ""
    query.text_changed.emit("")
    await frames(12)
    await click(menu.find_child("Route8", true, false))
    if not check(menu.get("SelectedKey").begins_with("3101:"), "Wrong Coda route"): return
    await click(query)
    await key(KEY_ESCAPE)
    if not check(not menu.visible and pause.visible, "Esc from search did not return to pause"): return
    await key(KEY_ESCAPE)
    var after = game.call("GetPortDiagnostics")
    if not check(after.position == before.position and after.script == before.script and after.ui == "AdvMain", "Reference menu moved the story"): return
    if not check(game.get("SavPath") == saves and FileAccess.get_sha256(saves + "sys.sav") == digest, "Reference browsing changed normal progress"): return
    await key(KEY_ESCAPE)
    await click(entry)
    await click(menu.find_child("Route2", true, false))
    if not await check_search(menu): return
    if not await jump(menu, "2004:86", "2004:83:20944"): return
    if not check(not game.is_visible_in_tree() and not game.can_process(), "Original game is still active"): return
    await key(KEY_ESCAPE)
    await click(current_scene.find_child("RemotePauseMenu", true, false).find_child("Reference", true, false))
    var second = current_scene.find_child("ReferenceMenu", true, false)
    if not await jump(second, "3014_3:58", "3014_3:56:19204"): return
    await key(KEY_ESCAPE)
    await click(current_scene.find_child("EndReference", true, false))
    await frames(8)
    after = game.call("GetPortDiagnostics")
    if not check(current_scene == game and game.can_process() and game.is_visible_in_tree() and after.position == before.position and after.script == before.script and after.ui == "AdvMain", "Failed to resume original dialogue"): return
    if not check(FileAccess.get_sha256(saves + "sys.sav") == digest, "Direct jump modified normal read flags"): return
    await key(KEY_ESCAPE)
    if not check(pause.is_visible_in_tree() and entry.is_visible_in_tree(), "Original pause menu broken after replay"): return
    await key(KEY_ESCAPE)
    for player in root.find_children("*", "AudioStreamPlayer", true, false):
        player.stop()
        player.stream = null
    for child in root.get_children(): child.queue_free()
    var until := Time.get_ticks_msec() + 120
    while Time.get_ticks_msec() < until:
        OS.delay_msec(4)
        await process_frame
    print("WA2_MAC_REFERENCE_OK")
    quit(0)
