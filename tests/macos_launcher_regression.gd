# SPDX-License-Identifier: Apache-2.0
# Use an isolated macOS test profile. Run with --resources <path> --language zh-Hans.
extends SceneTree

func _initialize() -> void:
    check_launcher.call_deferred()

func frames(count: int = 3) -> void:
    for i in count: await process_frame

func key(code: Key, sound: AudioStreamPlayer = null) -> void:
    for pressed in [true, false]:
        var event := InputEventKey.new()
        event.keycode = code
        event.pressed = pressed
        root.push_input(event, true)
        if pressed and sound != null and not expect(sound.playing, "Button did not play its sound on press"): return
        await process_frame
    await frames()

func click(button: Control, sound: AudioStreamPlayer = null) -> void:
    for pressed in [true, false]:
        var event := InputEventMouseButton.new()
        event.button_index = MOUSE_BUTTON_LEFT
        event.position = button.get_global_rect().get_center()
        event.global_position = event.position
        event.pressed = pressed
        root.push_input(event, true)
        if pressed and sound != null and not expect(sound.playing, "Button did not play its sound on press"): return
        await process_frame
    await frames()

func expect(ok: bool, reason: String) -> bool:
    if not ok:
        push_error("WA2_MAC_LAUNCHER " + reason)
        quit(1)
    return ok

func capture(name: String) -> void:
    if DisplayServer.get_name() == "headless": return
    RenderingServer.force_draw(false)
    root.get_texture().get_image().save_png("res://build/" + name + ".png")

func check_launcher() -> void:
    if not expect(OS.get_name() == "macOS" and OS.get_user_data_dir().get_file().begins_with("wa2-test-"), "Use an isolated test profile"): return
    var scene = load("res://scene/Launcher.tscn").instantiate()
    root.add_child(scene)
    current_scene = scene
    await frames(36)
    var music := scene.get_node_or_null("MenuPiano") as AudioStreamPlayer
    if not expect(music != null and music.playing and music.volume_linear > 0.0 and music.volume_linear < 0.18, "Launcher should fade in a quiet piano cue"): return
    var sound := scene.get_node_or_null("MenuClick") as AudioStreamPlayer
    if not expect(sound != null and sound.stream != null and sound.stream.get_length() < 0.16 and not sound.playing, "Expected a short, initially silent click"): return
    if not expect(sound.max_polyphony == 1 and sound.volume_linear > 0 and sound.volume_linear <= 0.18, "Click must be quiet and monophonic"): return
    await capture("mac-launch")
    var play: Button = scene.find_child("Play", true, false)
    var settings: Button = scene.find_child("LauncherSettings", true, false)
    var reference: Button = scene.find_child("Reference", true, false)
    if not expect(reference != null and reference.is_visible_in_tree() and reference.text == "参考存档", "Reference must be available directly at launch"): return
    if not expect(play != null and play.is_visible_in_tree() and "开始游戏" in play.text, "Chinese start action not visible"): return
    if not expect(settings != null and settings.is_visible_in_tree() and "设置" in settings.text, "Settings action missing"): return
    if not expect(root.gui_get_focus_owner() == play, "Play must have initial keyboard focus"): return
    await key(KEY_DOWN)
    if not expect(root.gui_get_focus_owner() == reference, "Down must select reference playback"): return
    if not expect(not sound.playing, "Moving focus must be silent"): return
    var original := music.stream
    await key(KEY_ENTER, sound)
    await frames(20)
    if not expect(music.playing and music.stream == original, "Music must continue while browsing references"): return
    var menu: Control = scene.find_child("ReferenceMenu", true, false)
    if not expect(menu != null and menu.is_visible_in_tree() and current_scene == scene, "Reference browser should open before the game title"): return
    await key(KEY_ESCAPE)
    if not expect(not menu.visible and root.gui_get_focus_owner() == reference, "Esc must return to launcher reference button"): return
    if not expect(music.playing and music.stream == original, "Back must not restart or stop the music"): return
    await key(KEY_DOWN)
    if not expect(root.gui_get_focus_owner() == settings, "Down must select launcher settings"): return
    await key(KEY_ENTER)
    await frames(18)
    var directory: LineEdit = scene.find_child("DataDirectory", true, false)
    var language: OptionButton = scene.find_child("Language", true, false)
    if not expect(directory != null and directory.is_visible_in_tree() and directory.text != "", "Game directory must be visible and editable"): return
    if not expect(language != null and language.is_visible_in_tree() and language.selected == 1, "Language selection missing"): return
    for node_name in ["ShowTouchMenu", "PauseOnFocusLoss", "Browse", "Done"]:
        var action: Control = scene.find_child(node_name, true, false)
        if not expect(action != null and action.is_visible_in_tree() and root.get_visible_rect().encloses(action.get_global_rect()), node_name + " is missing or off screen"): return
    await capture("mac-launch-settings")
    var previous := directory.text
    var show_corner: CheckButton = scene.find_child("ShowTouchMenu", true, false)
    var old_corner := show_corner.button_pressed
    var done: Button = scene.find_child("Done", true, false)
    var cancel: Button = scene.find_child("Cancel", true, false)
    var status: Label = scene.find_child("LauncherStatus", true, false)
    if not expect(status != null, "Launcher needs a place for validation errors"): return
    directory.text = OS.get_user_data_dir().path_join("invalid-path-for-test")
    await click(done)
    if not expect(status.is_visible_in_tree() and not status.text.is_empty(), "An invalid folder must stay editable and show an error"): return
    language.select(0)
    language.item_selected.emit(0)
    await frames(5)
    if not expect(done.text == "完了" and cancel.text == "キャンセル", "The launcher must preview the selected language"): return
    show_corner.button_pressed = not old_corner
    directory.grab_focus()
    await key(KEY_ESCAPE)
    await frames(16)
    if not expect(not directory.is_visible_in_tree() and settings.is_visible_in_tree(), "Esc should close settings without starting the game"): return
    sound.stop()
    await click(settings, sound)
    await frames(18)
    if not expect(directory.is_visible_in_tree() and directory.text == previous, "Esc did not restore the original directory"): return
    if not expect(language.selected == 1 and done.text == "完成" and show_corner.button_pressed == old_corner, "Esc must discard language and corner changes"): return
    if not expect(status.text.is_empty(), "An error leaked to the next settings session"): return
    await click(done)
    await frames(20)
    if not expect(play.is_visible_in_tree(), "Done did not return to launcher"): return
    if not expect(music.playing and music.stream == original, "Preferences must not interrupt the music"): return
    music.seek(original.get_length() - 0.12)
    var until := Time.get_ticks_msec() + 2500
    while not music.stream.loop and Time.get_ticks_msec() < until:
        OS.delay_msec(5)
        await process_frame
    if not expect(music.playing and music.stream.loop, "Music did not reach the looping segment"): return
    await click(scene.find_child("Licenses", true, false))
    await frames()
    var text_area: TextEdit = scene.find_children("*", "TextEdit", true, false)[0]
    if not expect(text_area.is_visible_in_tree() and "FFmpeg 7.1.5" in text_area.text, "Missing notices"): return
    await key(KEY_ESCAPE)
    if not expect(not text_area.is_visible_in_tree(), "Esc did not close notices"): return
    print("WA2_MAC_LAUNCHER_OK keyboard, menu sounds, looping music, settings, validation, folder, language, focus, cancellation, notices")
    music.stop()
    music.stream = null
    original = null
    for child in root.get_children(): child.queue_free()
    # Let the dummy audio thread finish its last mix before exiting.
    OS.delay_msec(120)
    await frames(4)
    quit(0)
