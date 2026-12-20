// SPDX-License-Identifier: Apache-2.0

// An unread stop is tied to the displayed message. Only a new request on
// that same message may turn a read-only skip into a forced skip.
public sealed class Wa2MacSkip
{
    private enum Mode { Idle, Read, Awaiting, Force }
    private Mode _mode;
    private bool _held, _fromHold;

    public bool AwaitingConfirmation => _mode == Mode.Awaiting;
    public bool Forced => _mode == Mode.Force;
    public bool Running => _mode is Mode.Read or Mode.Force;
    public bool Latched => Running && !_fromHold;

    public void Toggle(bool alreadyRead, bool allowUnread = true)
    {
        if (Running) Stop();
        else Begin(alreadyRead, allowUnread, fromHold: false);
    }

    // Only the rising edge can request skip. Keep tracking release while a
    // choice or menu is open, or a held key would restart on the next route.
    public bool Hold(bool down, bool alreadyRead, bool allowStart = true, bool allowUnread = true)
    {
        if (down == _held) return false;
        _held = down;
        if (!down)
        {
            if (_fromHold && Running) Stop();
            return false;
        }
        if (!allowStart || Running) return false;
        Begin(alreadyRead, allowUnread, fromHold: true);
        return true;
    }

    private void Begin(bool alreadyRead, bool allowUnread, bool fromHold)
    {
        _fromHold = fromHold;
        if (alreadyRead) _mode = Mode.Read;
        else _mode = allowUnread && AwaitingConfirmation ? Mode.Force : Mode.Awaiting;
    }

    public void Present(bool alreadyRead)
    {
        if (AwaitingConfirmation) _mode = Mode.Idle;
        if (!alreadyRead && _mode == Mode.Read) _mode = Mode.Awaiting;
    }

    public void Stop(bool preserveConfirmation = false)
    {
        if (!preserveConfirmation || !AwaitingConfirmation) _mode = Mode.Idle;
    }
}
