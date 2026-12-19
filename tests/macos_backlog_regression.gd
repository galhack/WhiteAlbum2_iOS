# SPDX-License-Identifier: Apache-2.0
# Run in a temporary macOS project named wa2-test-<id> with isolated user data.
# Pass -- --resources /path/to/Wa2Res --play --language zh-Hans --start-script 2004
# Script 2004 starts with a voiced line. Script 1001 covers a silent opening.
extends SceneTree

var game: Control
var adv: Control
var ui: Control

func _initialize() -> void:
    if DisplayServer.get_name() != "headless":
        DisplayServer.window_set_flag(DisplayServer.WINDOW_FLAG_NO_FOCUS, true)
        DisplayServer.window_set_flag(DisplayServer.WINDOW_FLAG_BORDERLESS, true)
        DisplayServer.window_set_position(Vector2i(-5000, 90))
    check_backlog.call_deferred()

func frames(count: int = 2) -> void:
    for frame in range(count):
        if paused and is_instance_valid(game):
            game.notification(MainLoop.NOTIFICATION_APPLICATION_FOCUS_IN)
        await process_frame

func require(condition: bool, message: String) -> bool:
    if not condition:
        push_error(message)
        quit(1)
    return condition

func wheel(button: MouseButton, modified := false) -> void:
    for pressed in [true, false]:
        var event := InputEventMouseButton.new()
        event.button_index = button
        event.pressed = pressed
        event.ctrl_pressed = modified
        event.position = Vector2(640, 320)
        event.global_position = event.position
        root.push_input(event, true)
    await frames()

func pan(delta: Vector2) -> void:
    var event := InputEventPanGesture.new()
    event.position = Vector2(640, 320)
    event.delta = delta
    root.push_input(event, true)
    await frames(1)

func key(code: Key) -> void:
    for pressed in [true, false]:
        var event := InputEventKey.new()
        event.pressed = pressed
        event.keycode = code
        root.push_input(event, true)
        await frames(1)

func click(button: BaseButton) -> void:
    for pressed in [true, false]:
        var event := InputEventMouseButton.new()
        event.button_index = MOUSE_BUTTON_LEFT
        event.pressed = pressed
        event.position = button.get_global_rect().get_center()
        event.global_position = event.position
        root.push_input(event, true)
        await frames(1)

func wait_for_dialogue() -> bool:
    for frame in range(2400):
        var state = game.call("GetPortDiagnostics")
        if state.ui == "AdvMain" and state.dialogue_state == "WAIT_CLICK" and not state.wait and not state.animation_wait:
            return true
        if frame % 120 == 0 and game.get("VideoPlayer").get("IsPlaying"):
            game.call("OnVideoFinished")
        await frames(1)
    return require(false, "No stable dialogue: " + str(game.call("GetPortDiagnostics")))

func check_scrolling(history: Control) -> bool:
    var bar: VScrollBar = history.get("ScrollBar")
    var bottom := bar.max_value
    if not require(bottom > 0 and bar.value == bottom, "History did not open at the most recent entry"): return false
    await wheel(MOUSE_BUTTON_WHEEL_UP)
    if not require(bar.value == bottom - 1, "Wheel did not go back exactly one entry"): return false
    await wheel(MOUSE_BUTTON_WHEEL_DOWN)
    if not require(bar.value == bottom, "Wheel did not return to the latest entry"): return false
    await pan(Vector2(0, -2))
    if not require(bar.value == bottom - 1, "Trackpad did not go back exactly one entry"): return false
    await key(KEY_DOWN)
    if not require(bar.value == bottom, "Keyboard did not return to the latest entry"): return false
    await key(KEY_ESCAPE)
    return require(adv.visible and not history.visible, "History opened more than once")

func check_backlog() -> void:
    var profile := OS.get_user_data_dir().get_file()
    if not require(OS.get_name() == "macOS" and (profile.begins_with("wa2-test-") or profile.begins_with("wa2-skip-qa-")), "Use a disposable Mac test profile"): return
    var launcher = load("res://scene/Launcher.tscn").instantiate()
    root.add_child(launcher)
    current_scene = launcher
    await frames(8)
    game = current_scene
    if not require(game != launcher, "Launch with --resources, --play and --start-script"): return
    ui = game.get("UiMgr")
    adv = game.get("AdvMain")
    if not await wait_for_dialogue(): return
    var history: Control = ui.get("BackLogMenu")
    var initial: Dictionary = game.call("GetPortDiagnostics")
    await wheel(MOUSE_BUTTON_WHEEL_DOWN)
    await wheel(MOUSE_BUTTON_WHEEL_UP, true)
    await pan(Vector2(4, -0.2))
    if not require(adv.visible and not history.visible, "Unrelated scroll opened history"): return
    game.set("AutoMode", true)
    await wheel(MOUSE_BUTTON_WHEEL_UP)
    if not require(history.visible and not adv.visible, "Wheel up did not open dialogue history"): return
    if not require(not game.get("AutoMode"), "History did not stop Auto"): return
    var entries: VBoxContainer = history.get("BackLogItems")
    if not require(entries.is_visible_in_tree() and entries.get_child_count() == 4, "Original four-row history is missing"): return
    var voice: TextureButton = entries.get_child(0).get("VoiceBtn")
    if initial.voice_count > 0:
        if not require(voice.is_visible_in_tree() and not voice.disabled, "Missing original replay button"): return
        var player: AudioStreamPlayer = game.get("SoundMgr").call("GetVoicePlayer", 0)
        player.stop()
        await click(voice)
        await click(voice)
        if not require(player.playing, "Original replay button did not play a voice"): return
        if not require(game.call("GetPortDiagnostics").voice_count == initial.voice_count, "Replay duplicated dialogue voice records"): return
        print("WA2_MAC_BACKLOG_REPLAY_OK")
    elif not require(not voice.is_visible_in_tree(), "Silent line has a replay button"): return
    await key(KEY_ESCAPE)
    if not require(adv.visible and not history.visible, "Esc did not return to dialogue"): return
    await key(KEY_ESCAPE)
    await wheel(MOUSE_BUTTON_WHEEL_UP)
    if not require(game.call("GetPortDiagnostics")["ui"] == "RemotePauseMenu", "Scroll leaked through pause"): return
    await key(KEY_RIGHT)
    await key(KEY_ENTER)
    if not require(history.visible and entries.is_visible_in_tree(), "Pause did not open the original history"): return
    await key(KEY_ESCAPE)
    if not require(adv.visible and not history.visible, "Pause history did not return to dialogue"): return
    game.call("BeginPortRemoteChoiceProbe")
    await wheel(MOUSE_BUTTON_WHEEL_UP)
    if not require(adv.get("SelectMessageContainer").visible and not history.visible, "Scroll interrupted a choice"): return
    game.call("EndPortRemoteChoiceProbe")
    adv.call("SetNovelMode", true)
    await pan(Vector2(0, -0.3))
    var novel: Control = ui.get("NovelBackLogMenu")
    if not require(not novel.visible, "A tiny trackpad movement opened history"): return
    await pan(Vector2(0, -0.5))
    if not require(novel.visible and not adv.visible, "Trackpad up did not open novel history"): return
    var back: TextureButton = novel.get("ExitBtn")
    if not require(back.is_visible_in_tree() and back.texture_normal != null and novel.get("TextLabel").is_visible_in_tree(), "Original novel history is missing"): return
    await click(back)
    if not require(adv.visible and not novel.visible, "Back did not return to the novel"): return
    adv.call("SetNovelMode", false)
    if not require(game.call("GetPortDiagnostics").position == initial.position, "History advanced the story"): return
    for _line in range(9):
        await key(KEY_ENTER)
        if not await wait_for_dialogue(): return
    var position = game.call("GetPortDiagnostics").position
    await wheel(MOUSE_BUTTON_WHEEL_UP)
    if not await check_scrolling(history): return
    adv.call("SetNovelMode", true)
    await wheel(MOUSE_BUTTON_WHEEL_UP)
    if not await check_scrolling(novel): return
    if not require(game.call("GetPortDiagnostics").position == position, "Scrolling changed the story position"): return
    # The real-time audio mixer can lag behind the fixed-step test clock.
    for player in root.find_children("*", "AudioStreamPlayer", true, false):
        player.stop()
        player.stream = null
    for child in root.get_children(): child.queue_free()
    var until := Time.get_ticks_msec() + 120
    while Time.get_ticks_msec() < until:
        OS.delay_msec(4)
        await process_frame
    print("WA2_MAC_BACKLOG_OK")
    quit(0)
