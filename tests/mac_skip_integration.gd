# SPDX-License-Identifier: Apache-2.0
# Use tests/mac_skip_integration.py. Never run against the player's save profile.
extends SceneTree

var game: Node
var adv: Control

func _initialize() -> void:
    # Saving a slot captures a rendered frame. macOS may clamp --position
    # to the active screen unless the window is borderless.
    DisplayServer.window_set_flag(DisplayServer.WINDOW_FLAG_NO_FOCUS, true)
    DisplayServer.window_set_flag(DisplayServer.WINDOW_FLAG_BORDERLESS, true)
    DisplayServer.window_set_position(Vector2i(-5000, 90))
    run.call_deferred()

func frames(count: int = 1) -> void:
    for _i in range(count):
        if paused and is_instance_valid(game):
            game.notification(MainLoop.NOTIFICATION_APPLICATION_FOCUS_IN)
        await process_frame

func check(ok: bool, reason: String) -> bool:
    if ok: return true
    push_error("WA2_SKIP_FAIL " + reason)
    quit(1)
    return false

func stable() -> bool:
    var state: Dictionary = game.call("GetPortDiagnostics")
    return adv.is_visible_in_tree() and state.ui == "AdvMain" and state.dialogue_state == "WAIT_CLICK" and not state.wait \
        and not state.animation_wait and not adv.get("SelectMessageContainer").visible \
        and not str(adv.get("TextLabel").get("Text")).is_empty()

func location() -> Array:
    var state: Dictionary = game.call("GetPortDiagnostics")
    return [state.script, state.position, game.get("CurMessageIdx")]

func click(point: Vector2, button: MouseButton = MOUSE_BUTTON_LEFT) -> void:
    for pressed in [true, false]:
        var event := InputEventMouseButton.new()
        event.button_index = button
        event.position = point
        event.global_position = point
        event.pressed = pressed
        root.push_input(event, true)
        await frames()

func key(code: Key) -> void:
    for pressed in [true, false]:
        var event := InputEventKey.new()
        event.keycode = code
        event.pressed = pressed
        root.push_input(event, true)
        await frames()
    await frames(4)

func hold_skip(pressed: bool) -> void:
    # Feed the project's keyboard binding through Godot's input map.
    var event: InputEventKey = InputMap.action_get_events("Skip")[0].duplicate()
    event.pressed = pressed
    Input.parse_input_event(event)

func skip_button() -> void:
    var button: BaseButton = adv.get("SkipButton")
    await click(button.get_global_rect().get_center())

func notice_text() -> String:
    var notice: Label = adv.get_node_or_null("MacSkipNotice")
    return notice.text if notice and notice.is_visible_in_tree() else ""

func confirmation_shown(read_only: bool = false) -> bool:
    var text := notice_text()
    if read_only:
        if "仅跳过已读" not in text and "既読のみ" not in text: return false
    elif "再按" not in text and "もう一度" not in text: return false
    var notice: Label = adv.get_node("MacSkipNotice")
    return notice.mouse_filter == Control.MOUSE_FILTER_IGNORE and root.get_visible_rect().encloses(notice.get_global_rect())

func skip_menu(confirm: bool, disabled: bool = false) -> bool:
    await key(KEY_ESCAPE)
    await frames(18)
    var menu: Control = root.find_child("RemotePauseMenu", true, false)
    if not check(menu != null and menu.visible, "Esc did not open pause"): return false
    if not check(notice_text().is_empty(), "Skip notice remained visible over pause"): return false
    var button: Button = menu.find_child("Skip", true, false)
    if not check(button != null and button.is_visible_in_tree(), "Missing pause menu skip"): return false
    var labels := ["跳过未读", "未読もスキップ"] if confirm else ["跳过已读", "既読スキップ"]
    if not check(button.text in labels and button.disabled == disabled, "Pause Skip does not match confirmation state"): return false
    await click(button.get_global_rect().get_center())
    if disabled:
        if not check(menu.visible, "Disabled Skip closed pause"): return false
        await key(KEY_ESCAPE)
    return check(not menu.visible, "Pause menu did not close after Skip")

func stopped() -> bool:
    return not game.call("CanSkip") and not game.get("SkipMode") and not game.get("Skipping")

func wait_at_new_line(previous: Array) -> bool:
    for _i in range(900):
        if location() != previous and stable() and stopped():
            return true
        await frames()
    return check(false, "Failed to stop at a different line after " + str(previous))

func manual_advance() -> bool:
    var previous := location()
    for _segment in range(10):
        await key(KEY_ENTER)
        for _i in range(900):
            if stable(): break
            await frames()
        if stable() and location() != previous: return true
    return check(false, "Single-step advance failed at " + str(previous))

func several_unread(previous: Array) -> bool:
    var seen := {}
    for _i in range(360):
        var line := location()
        if line[2] != previous[2] and game.get("HasReadMessage") == false:
            seen[line[2]] = true
            if seen.size() >= 2:
                return check(game.call("CanSkip"), "Force-skip stopped on another unread line")
        await frames()
    return check(false, "Force-skip did not cross multiple unread messages")

func slot(save: bool) -> bool:
    var ui: Node = game.get("UiMgr")
    var menu: Control = ui.get("LoadSaveMenu")
    var confirm: Control = ui.get("UIConfirm")
    var opener: BaseButton = adv.get("SaveButton" if save else "LoadButton")
    await click(opener.get_global_rect().get_center())
    await frames(60)
    if not check(menu.visible, "Could not open save/load page"): return false
    if save and not check(not menu.call("IsValidSaveData", 0), "Refusing to overwrite an existing slot"): return false
    var first_slot: BaseButton = menu.get("DataSlots").get_child(0)
    await click(first_slot.get_global_rect().get_center())
    await frames(6)
    if confirm.get("ConfirmBtn").is_visible_in_tree():
        await click(confirm.get("ConfirmBtn").get_global_rect().get_center())
    await frames(150)
    return check(not menu.visible and not confirm.visible and menu.call("IsValidSaveData", 0) and stable(), "Could not save/load test slot")

func fresh() -> bool:
    var first := location()
    if not check(game.get("HasReadMessage") == false, "Expected fresh test storage"): return false
    if not check(adv.get("SkipButton").is_visible_in_tree(), "Skip button hidden"): return false
    await skip_button()
    await frames(40)
    print("WA2_SKIP_CHECK first=", first, " now=", location(), " allowed=", game.call("CanSkip"), " mode=", game.get("SkipMode"))
    if not check(stopped() and location() == first and stable(), "First click skipped an unread line"): return false
    if not check(confirmation_shown(), "First click did not show a visible unread hint"): return false
    return await skip_setting(false)

func skip_setting(expect_read_only: bool, change: bool = false) -> bool:
    var before := location()
    await click(adv.get("OptionButton").get_global_rect().get_center())
    await frames(45)
    var options: Control = game.get("UiMgr").get("OptionsMenu")
    var all_text: BaseButton = options.get("MsgCutOptinAllBtn")
    var read_only: BaseButton = options.get("MsgCutOptinReadBtn")
    if not check(all_text.is_visible_in_tree() and read_only.is_visible_in_tree(), "Original skip settings are missing"): return false
    if not check(read_only.button_pressed == expect_read_only and all_text.button_pressed != expect_read_only,
            "Skip preference was lost"): return false
    if change:
        var target := all_text if expect_read_only else read_only
        await click(target.get_global_rect().get_center())
        if not check(target.button_pressed, "Could not change skip preference"): return false
    await key(KEY_ESCAPE)
    await frames(45)
    return check(stable() and location() == before, "Settings changed the current dialogue")

func replay() -> bool:
    var first := location()
    if not check(game.get("HasReadMessage") == true, "First line lost read status on restart"): return false
    if not await slot(true): return false
    await skip_button()
    if not await wait_at_new_line(first): return false
    var boundary := location()
    if not check(game.get("HasReadMessage") == false, "Did not stop on unread content"): return false
    await frames(45)
    if not check(stopped() and location() == boundary, "Stopped only momentarily"): return false
    if not check(confirmation_shown(), "Automatic unread stop did not show the hint"): return false
    await skip_button()
    if not await several_unread(boundary): return false
    if not check(not notice_text().is_empty() and not confirmation_shown(), "Skip hint did not switch to continuous mode"): return false
    await key(KEY_ENTER)
    if not check(stopped(), "Manual cancel left skip active"): return false
    if not check(notice_text().is_empty(), "Skip hint remained after manual cancel"): return false
    await frames(90)
    if not await slot(false): return false
    if not check(location() == first and stopped(), "Loading the old slot did not restore a stable first line"): return false
    if not await manual_advance(): return false
    if not check(location() == boundary and game.get("HasReadMessage"), "Wrong first unread boundary or slot rolled back read data"): return false
    await skip_button()
    if not await wait_at_new_line(boundary): return false
    var later := location()
    if not check(game.get("HasReadMessage") == false and later[2] >= boundary[2] + 3,
            "A saved slot forgot unread messages already traversed"): return false
    print("WA2_SKIP_BOUNDARIES ", first, " -> ", boundary, " -> ", later)

    # A regular click after a stop invalidates its confirmation.
    if not await manual_advance(): return false
    var before := location()
    await skip_button()
    if not check(stopped() and location() == before, "Manual advance left stale confirmation"): return false
    await click(Vector2(500, 200), MOUSE_BUTTON_WHEEL_UP)
    await frames(45)
    if not check(game.get("UiMgr").get("BackLogMenu").visible, "Wheel did not open history"): return false
    await key(KEY_ESCAPE)
    await frames(45)
    if not check(stable() and location() == before, "Closing history moved the story"): return false
    if not await skip_menu(false): return false
    await frames(30)
    if not check(stopped() and location() == before, "Esc > Skip crossed a fresh line"): return false
    if not check(confirmation_shown(), "Esc > Skip did not show the unread hint"): return false
    if not await skip_menu(true): return false
    if not await several_unread(before): return false
    await click(Vector2(500, 200))
    if not check(stopped(), "Pointer did not cancel skip"): return false
    await frames(90)

    if not await manual_advance(): return false
    before = location()
    await click(adv.get("AutoButton").get_global_rect().get_center())
    if not check(game.get("AutoMode"), "Auto did not start"): return false
    hold_skip(true)
    await frames(90)
    if not check(not game.get("AutoMode"), "Auto remained enabled during an unread stop"): return false
    if not check(not game.call("CanSkip") and location() == before, "Holding the same key bypassed confirmation"): return false
    if not check(confirmation_shown(), "Held skip key did not show the unread hint"): return false
    hold_skip(false)
    await frames(5)
    hold_skip(true)
    if not await several_unread(before): return false
    hold_skip(false)
    await frames(4)
    if not check(stopped(), "Releasing the key did not stop skipping"): return false
    if not check(notice_text().is_empty(), "Skip hint remained after releasing Skip"): return false
    await frames(90)

    if not await manual_advance(): return false
    before = location()
    await skip_button()
    hold_skip(true)
    if not await several_unread(before): return false
    await click(Vector2(500, 200))
    await frames(90)
    if not check(not game.call("CanSkip") and not game.get("ForceSkippingUnread") and notice_text().is_empty(),
            "A held key resumed skip after a click"): return false
    hold_skip(false)
    await frames(5)
    return check(stopped(), "Skip remained active after click and key release")

# In the main game's 2004 script, the first two choices lead to messages 42 and 83.
# Reuse the same isolated profile and actually select each route in a new process.
func route(second: bool) -> bool:
    if not check(game.get("HasReadMessage") == second, "Read state leaked across scripts or was lost on replay"): return false
    if not second:
        var first := location()
        await skip_button()
        if not check(stopped() and location() == first, "New chapter did not wait for confirmation"): return false
    if second: hold_skip(true)
    else: await skip_button()
    var choices: Control = adv.get("SelectMessageContainer")
    for _i in range(1800):
        if choices.visible: break
        await frames()
    if not check(choices.visible and stopped(), "Skip did not stop at the route choice"): return false
    var at_choice := location()
    await frames(45)
    if not check(choices.visible and location() == at_choice, "Story selected a route without input"): return false
    if not check(notice_text().is_empty(), "Skip hint obscured a route choice"): return false
    await key(KEY_ESCAPE)
    var menu: Control = root.find_child("RemotePauseMenu", true, false)
    if not check(menu != null and menu.visible and menu.find_child("Skip", true, false).disabled \
            and menu.find_child("Auto", true, false).disabled, "Pause offered skip or auto during a choice"): return false
    await key(KEY_ESCAPE)
    if not check(choices.visible and stopped() and location() == at_choice, "Pause changed the pending choice"): return false
    var enabled := []
    for child in choices.get_children():
        if child.is_visible_in_tree() and not child.disabled: enabled.append(child)
    if not check(enabled.size() == 2, "Expected the first two-way choice in 2004"): return false
    await click(enabled[int(second)].get_global_rect().get_center())
    if second:
        await frames(90)
        if not check(not game.call("CanSkip") and notice_text().is_empty(), "Held key reactivated after choice"): return false
        hold_skip(false)
        await frames(3)
    if not await wait_at_new_line(at_choice): return false
    var after := location()
    print("WA2_SKIP_ROUTE ", at_choice, " -> ", after)
    if not check(notice_text().is_empty(), "Skip hint remained after the choice"): return false
    return check(after[0] == "2004" and after[2] == (83 if second else 42) and game.get("HasReadMessage") == false,
            "Skip crossed the selected route's first unread line")

# 1002 begins with two voiced messages. Restoring the first silences the previous
# voice so its playback cannot be mistaken for the next line's audio.
func voice_boundary() -> bool:
    var first := location()
    var voice: AudioStreamPlayer = game.get("SoundMgr").get_node("VoiceAudio0")
    if not check(game.call("VerifyPortSaveRoundTrip"), "Voice fixture could not save/load"): return false
    await frames(30)
    if not check(not voice.playing and game.get("HasReadMessage"), "Voice fixture did not reset"): return false
    await skip_button()
    for _i in range(600):
        if game.get("CurMessageIdx") == 1: break
        await frames()
    if not check(game.get("CurMessageIdx") == 1 and not game.get("HasReadMessage") and stopped() and voice.playing,
            "First unread message lost its voice when skipping"): return false
    if not await wait_at_new_line(first): return false
    return await skip_setting(false, true)

# The previous process chose the original read-only setting. Its first two
# lines are now read, so skipping either one should stop on the third.
func strict_read_only() -> bool:
    if not await skip_setting(true): return false
    var first := location()
    await skip_button()
    if not await wait_at_new_line(first): return false
    var boundary := location()
    if not check(boundary[2] == 2 and not game.get("HasReadMessage"), "Read-only skipped the wrong lines"): return false
    await skip_button()
    await frames(40)
    if not check(stopped() and location() == boundary, "Read-only allowed a second click through unread text"): return false
    if not check(confirmation_shown(true), "Read-only showed an incorrect unread hint"): return false
    hold_skip(true)
    await frames(90)
    hold_skip(false)
    await frames(5)
    if not check(stopped() and location() == boundary, "Read-only allowed a held key through unread text"): return false
    if not await skip_menu(false, true): return false
    await frames(30)
    if not check(stopped() and location() == boundary, "Read-only allowed Esc > Skip through unread text"): return false
    if not await skip_setting(true, true): return false
    await skip_button()
    await frames(5)
    if not check(stopped() and location() == boundary and confirmation_shown(), "Switching to all text bypassed the first stop"): return false
    await skip_button()
    return await several_unread(boundary)

func run() -> void:
    var profile := OS.get_environment("WA2_MAC_SKIP_PROFILE")
    var home := OS.get_environment("CFFIXED_USER_HOME").simplify_path()
    var storage := OS.get_user_data_dir().simplify_path()
    if not check(OS.get_name() == "macOS" and profile.begins_with("wa2-skip-qa-") \
            and home.is_absolute_path() and storage.begins_with(home + "/") and storage.get_file() == profile, "Use a dedicated macOS test profile"): return
    var phase := OS.get_environment("WA2_MAC_SKIP_PHASE")
    if not check(phase in ["fresh", "replay", "route1", "route2", "voice", "strict"], "Unknown test phase"): return
    if not check(DirAccess.dir_exists_absolute(ProjectSettings.globalize_path("user://saves")) == (phase != "fresh"),
            "Refusing unexpected existing data or missing initial profile"): return
    var launcher = load("res://scene/Launcher.tscn").instantiate()
    root.add_child(launcher)
    current_scene = launcher
    for _i in range(240):
        if current_scene != launcher: break
        await frames()
    game = current_scene
    if not check(is_instance_valid(game) and game != launcher and game.has_method("GetPortDiagnostics"), "Debug launcher did not open game"): return
    adv = game.get("AdvMain")
    for i in range(6000):
        if stable(): break
        if i % 120 == 0 and game.get("VideoPlayer").get("IsPlaying"):
            game.call("OnVideoFinished")
        await frames()
    if not check(stable(), "No stable dialogue: " + str(game.call("GetPortDiagnostics"))): return
    match phase:
        "fresh":
            if not await fresh(): return
        "replay":
            if not await replay(): return
        "route1", "route2":
            if not await route(phase == "route2"): return
        "voice":
            if not await voice_boundary(): return
        "strict":
            if not await strict_read_only(): return
    # With --fixed-fps the story clock may outrun the dummy audio mixer.
    # Release voices and let the mixer drain before shutting the scene down.
    for player in root.find_children("*", "AudioStreamPlayer", true, false):
        player.stop()
        player.stream = null
    for child in root.get_children():
        child.queue_free()
    var drain_until := Time.get_ticks_msec() + 120
    while Time.get_ticks_msec() < drain_until:
        OS.delay_msec(4)
        await process_frame
    print("WA2_SKIP_OK ", phase)
    quit(0)
