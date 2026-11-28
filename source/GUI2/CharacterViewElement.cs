using Cairo;
using System;
using System.Collections.Generic;
using System.Text;
using Vintagestory.API.Client;

namespace PlayerModelLib.GUI2;

public class CharacterViewElement : GuiElement
{
    private ICoreClientAPI _capi;

    public CharacterViewElement(ICoreClientAPI capi, ElementBounds bounds) : base(capi, bounds)
    {
        _capi = capi;
    }
    public override void ComposeElements(Context ctxStatic, ImageSurface surface)
    {
        GuiComposer composer = GuiComposer.CreateEmpty(_capi);
        composer.
    }
}
