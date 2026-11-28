using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace AstroDX.Runtime.Content
{
    /// <summary>
    ///     Skin manifest DTOs mirroring the published official schema
    ///     (https://wiki.astrodx.com/en/skin-creation/manifest).
    ///     Parsed with JsonUtility only — no external JSON dependency.
    ///     Field names here are lowercase snake_case to match skin.json keys exactly;
    ///     JsonUtility is case-sensitive, so the raw JSON is reshaped by a small
    ///     pre-normalizer in <see cref="SkinManifestParser" /> when authors use the
    ///     documented camelCase aliases (e.g. "pivotX").
    /// </summary>
    [Serializable]
    public sealed class SkinManifest
    {
        public string name = string.Empty;
        public string designer = string.Empty;
        public SpriteDefinitionJson ring;
        public string tap_color;
        public string each_color;
        public string break_color;
        public string mine_color;
        public string slide_color;
        public SpriteDefinitionJson tap;
        public SpriteDefinitionJson tap_each;
        public SpriteDefinitionJson tap_break;
        public SpriteDefinitionJson tap_mine;
        public SpriteDefinitionJson tap_ex;
        public SpriteDefinitionJson star;
        public SpriteDefinitionJson star_alt;
        public SpriteDefinitionJson star_each;
        public SpriteDefinitionJson star_break;
        public SpriteDefinitionJson star_mine;
        public SpriteDefinitionJson star_ex;
        public SpriteDefinitionJson hold;
        public SpriteDefinitionJson hold_each;
        public SpriteDefinitionJson hold_break;
        public SpriteDefinitionJson hold_mine;
        public SpriteDefinitionJson hold_slide;
        public SpriteDefinitionJson hold_ex;
        public SpriteDefinitionJson hold_active;
        public SpriteDefinitionJson hold_each_active;
        public SpriteDefinitionJson hold_break_active;
        public SpriteDefinitionJson hold_mine_active;
        public SpriteDefinitionJson hold_slide_active;
        public SpriteDefinitionJson touch;
        public SpriteDefinitionJson touch_each;
        public SpriteDefinitionJson touch_break;
        public SpriteDefinitionJson touch_mine;
        public SpriteDefinitionJson touch_hit;
        public SpriteDefinitionJson touch_stack;
        public SpriteDefinitionJson touch_star;
        public SpriteDefinitionJson touch_star_alt;
        public SpriteDefinitionJson touch_star_each;
        public SpriteDefinitionJson touch_star_break;
        public SpriteDefinitionJson touch_star_mine;
        public SpriteDefinitionJson touch_star_hit;
        public SpriteDefinitionJson touch_hold_tr;
        public SpriteDefinitionJson touch_hold_br;
        public SpriteDefinitionJson touch_hold_bl;
        public SpriteDefinitionJson touch_hold_tl;
        public SpriteDefinitionJson touch_hold_break;
        public SpriteDefinitionJson touch_hold_mine;
        public SpriteDefinitionJson touch_hold_bg;
        public SpriteDefinitionJson touch_hold_break_bg;
        public SpriteDefinitionJson touch_hold_mine_bg;
        public SpriteDefinitionJson touch_dot;
        public SpriteDefinitionJson touch_dot_each;
        public SpriteDefinitionJson touch_dot_break;
        public SpriteDefinitionJson touch_dot_mine;
        public SpriteDefinitionJson arrow;
        public SpriteDefinitionJson arrow_each;
        public SpriteDefinitionJson arrow_break;
        public SpriteDefinitionJson fan;
        public SpriteDefinitionJson fan_each;
        public SpriteDefinitionJson fan_break;
        public SpriteDefinitionJson fan_erosion;
    }

    /// <summary>
    ///     One sprite entry. Documented defaults (manifest page):
    ///     ppu=200 (ring 115, fan 58), pivot_x=0, pivot_y=0,
    ///     top=0, bottom=0. Pivots are NORMALIZED 0..1 from the left/bottom
    ///     edge — NOT pixel offsets from center. top/bottom are 9-slice
    ///     borders measured in pixels from the top/bottom edge.
    /// </summary>
    [Serializable]
    public sealed class SpriteDefinitionJson
    {
        public string path = string.Empty;
        public float ppu = 200f;
        public float pivot_x;
        public float pivot_y;
        public float top;
        public float bottom;
    }
}
