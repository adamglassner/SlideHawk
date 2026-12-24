"""Builds SlideHawk's icon fonts from Microsoft's Fluent UI System Icons (MIT) and writes the matching C# constants.

Each icon gets a private-use code point; the app refers to icons by name through the Ic class (Models/Ic.cs),
e.g. Text="{x:Static m:Ic.Home}" in XAML or Ic.Home in code.

    python tools/make_icon_font.py <path to fluentui-system-icons/fonts>

Output: src/SlideHawk.Desktop/Assets/Fonts/SlideHawkIcons-{Regular,Filled}.ttf and src/SlideHawk.Desktop/Models/Ic.cs
"""
import json, sys
from fontTools import subset
from fontTools.ttLib import TTFont
from fontTools.ttLib.tables._c_m_a_p import cmap_format_4

# C# name -> Fluent icon name. Code points are assigned in this order from U+E000, so only ever append.
ICONS = [
    ('Home', 'home'), ('Slide', 'slide_text'), ('Slides', 'slide_multiple'), ('SlideAdd', 'slide_add'), ('Layout', 'slide_layout'),
    ('Play', 'play'), ('PlayCircle', 'play_circle'), ('Pause', 'pause'), ('Stop', 'stop'), ('Presenter', 'presenter'),
    ('Transition', 'slide_transition'), ('DesignIdeas', 'design_ideas'), ('Sorter', 'slide_grid'), ('Outline', 'text_bullet_list_ltr'), ('NumberList', 'text_number_list_ltr'),
    ('Record', 'slide_record'), ('Mic', 'mic'), ('Hide', 'slide_hide'), ('SlideSize', 'slide_size'), ('Image', 'image'),
    ('Images', 'image_multiple'), ('Shapes', 'shapes'), ('TextBox', 'text_t'), ('Font', 'text_font'), ('Bold', 'text_bold'),
    ('Italic', 'text_italic'), ('Underline', 'text_underline'), ('AlignLeft', 'text_align_left'), ('Brush', 'paint_brush'), ('Color', 'color'),
    ('Video', 'video'), ('Table', 'table'), ('Chart', 'chart_multiple'), ('Pie', 'data_pie'), ('BarChart', 'data_bar_vertical'),
    ('Note', 'note'), ('Comment', 'comment'), ('Comments', 'comment_multiple'), ('People', 'people_team'), ('Shared', 'share'),
    ('FullScreen', 'full_screen_maximize'), ('Timer', 'timer'), ('Pen', 'pen'), ('Ink', 'ink_stroke'), ('Cursor', 'cursor'),
    ('Layer', 'layer'), ('Emoji', 'emoji'), ('Icons', 'icons'), ('Library', 'library'), ('Ruler', 'ruler'),
    ('Grid', 'grid'), ('Desktop', 'desktop'), ('TextEffects', 'text_effects'), ('Sticker', 'sticker'), ('Filmstrip', 'filmstrip'),
    ('Speaker', 'speaker_2'), ('Template', 'document_one_page'), ('Settings', 'settings'), ('Sun', 'weather_sunny'), ('Moon', 'weather_moon'),
    ('Add', 'add'), ('Search', 'search'), ('ChevronDown', 'chevron_down'), ('ChevronRight', 'chevron_right'), ('ChevronLeft', 'chevron_left'),
    ('More', 'more_horizontal'), ('Star', 'star'), ('Filter', 'filter'), ('Sort', 'arrow_sort'), ('Clock', 'clock'),
    ('Check', 'checkmark'), ('CheckCircle', 'checkmark_circle'), ('Dismiss', 'dismiss'), ('Folder', 'folder'), ('FolderOpen', 'folder_open'),
    ('Download', 'arrow_download'), ('Sparkle', 'sparkle'), ('Cloud', 'cloud'), ('Info', 'info'), ('Warning', 'warning'),
    ('ZoomIn', 'zoom_in'), ('ZoomOut', 'zoom_out'), ('ZoomFit', 'zoom_fit'), ('Undo', 'arrow_undo'), ('Redo', 'arrow_redo'),
    ('Save', 'save'), ('Print', 'print'), ('Export', 'arrow_export_ltr'), ('Import', 'arrow_import'), ('Delete', 'delete'),
    ('Copy', 'copy'), ('Clipboard', 'clipboard_paste'), ('Lock', 'lock_closed'), ('Sync', 'arrow_sync'), ('Help', 'question_circle'),
    ('Mail', 'mail'), ('Pdf', 'document_pdf'), ('Idea', 'lightbulb'), ('History', 'history'), ('Eye', 'eye'),
    ('ArrowRight', 'arrow_right'), ('ArrowLeft', 'arrow_left'), ('Section', 'tab_desktop'), ('Briefcase', 'briefcase'), ('Calendar', 'calendar_ltr'),
    ('Pin', 'pin'), ('Wand', 'wand'), ('Translate', 'translate'), ('Accessibility', 'accessibility'), ('Globe', 'globe'),

    ('AlignCenter', 'text_align_center'), ('AlignRight', 'text_align_right'), ('AlignJustify', 'text_align_justify'), ('IndentMore', 'text_indent_increase_ltr'), ('IndentLess', 'text_indent_decrease_ltr'),
    ('Strike', 'text_strikethrough'), ('FontSize', 'text_font_size'), ('LineColor', 'color_line'), ('FillColor', 'color_fill'), ('ObjLeft', 'align_left'),
    ('ObjCenter', 'align_center_horizontal'), ('ObjRight', 'align_right'), ('ObjTop', 'align_top'), ('ObjMiddle', 'align_center_vertical'), ('ObjBottom', 'align_bottom'),
    ('SpaceH', 'align_space_evenly_horizontal'), ('SpaceV', 'align_space_evenly_vertical'), ('Cut', 'cut'), ('Unlock', 'lock_open'), ('ToBack', 'position_to_back'),
    ('ToFront', 'position_to_front'), ('Backward', 'position_backward'), ('Forward', 'position_forward'), ('FlipH', 'flip_horizontal'), ('FlipV', 'flip_vertical'),
    ('Rotate', 'arrow_rotate_clockwise'), ('PaintBucket', 'paint_bucket'), ('TableEdit', 'table_edit'), ('LineChart', 'data_line'), ('AreaChart', 'data_area'),
    ('HBarChart', 'data_bar_horizontal'), ('ImageAdd', 'image_add'), ('ImageEdit', 'image_edit'), ('Rename', 'rename'), ('Square', 'square'),
    ('Circle', 'circle'), ('Triangle', 'triangle'), ('Diamond', 'diamond'), ('Heart', 'heart'), ('LineH', 'line_horizontal_1'),
    ('Resize', 'resize'), ('SaveCopy', 'save_copy'), ('FolderAdd', 'folder_add'), ('DocAdd', 'document_add'), ('TextEdit', 'slide_text_edit'),
    ('Move', 'arrow_move'), ('Group', 'group'), ('Eyedropper', 'eyedropper'), ('Next', 'arrow_next'), ('Previous', 'arrow_previous'),

    ('Highlighter', 'highlight'), ('Eraser', 'eraser'), ('Laser', 'target'), ('Audio', 'music_note_2'), ('ArrowUp', 'arrow_up'),
    ('ArrowDown', 'arrow_down'), ('Animation', 'star_emphasis'), ('Entrance', 'arrow_enter'), ('Emphasis', 'flash'), ('Exit', 'eye_off'),
    ('Repeat', 'arrow_repeat_all'), ('Mute', 'speaker_mute'), ('VideoClip', 'video_clip'), ('Tap', 'tap_single'), ('Timeline', 'timeline'),
    ('BookOpen', 'book_open'), ('OutlineTree', 'text_bullet_list_tree'), ('PenSparkle', 'pen_sparkle'), ('Morph', 'shape_union'), ('Maximize', 'arrow_maximize'),
    ('Send', 'send'), ('Link', 'link'), ('Symbols', 'symbols'), ('Diagram', 'diagram'), ('Screenshot', 'screenshot'), ('Footer', 'document_footer'),
    ('Compare', 'branch_compare'), ('Flag', 'flag'), ('Shield', 'shield_checkmark'), ('RecordStop', 'record_stop'), ('MicRecord', 'mic_record'), ('CalendarDate', 'calendar_date'),
]
CP = {name: 0xE000 + i for i, (name, _) in enumerate(ICONS)}


def build(src_dir, style, family, out_dir):
    names = json.load(open(f'{src_dir}/FluentSystemIcons-{style}.json'))
    font = TTFont(f'{src_dir}/FluentSystemIcons-{style}.ttf')
    cmap = font.getBestCmap()
    chosen = {}
    for name, fluent in ICONS:
        for size in (20, 24, 16, 28):
            key = f'ic_fluent_{fluent}_{size}_{style.lower()}'
            if key in names:
                chosen[CP[name]] = cmap[names[key]]
                break
        else:
            sys.exit(f'missing icon: {fluent} ({style})')
    opts = subset.Options()
    opts.glyph_names = True
    opts.notdef_outline = True
    opts.name_IDs = ['*']
    opts.layout_features = []
    sub = subset.Subsetter(opts)
    sub.populate(glyphs=sorted(set(chosen.values())))
    sub.subset(font)
    table = cmap_format_4(4)
    table.platformID, table.platEncID, table.language = 3, 1, 0
    table.cmap = chosen
    font['cmap'].tables = [table]
    for rec in font['name'].names:
        if rec.nameID in (1, 4, 16):
            rec.string = family
        elif rec.nameID == 6:
            rec.string = family.replace(' ', '')
        elif rec.nameID in (2, 17):
            rec.string = 'Regular'
    out = f'{out_dir}/SlideHawkIcons-{style}.ttf'
    font.save(out)
    print(out, len(chosen), 'icons')


def write_constants(path):
    lines = [
        '// Generated by tools/make_icon_font.py. Do not edit by hand; add icons there and re-run it.',
        'namespace SlideHawk.Models;',
        '',
        '/// <summary>Icon glyphs in the SlideHawk icon fonts (Fluent UI System Icons). XAML: {x:Static m:Ic.Home}.</summary>',
        'public static class Ic',
        '{',
    ]
    for name, fluent in ICONS:
        lines.append(f'    public const string {name} = "\\u{CP[name]:04X}"; // {fluent}')
    lines.append('}')
    open(path, 'w', newline='\n').write('\n'.join(lines) + '\n')
    print(path)


if __name__ == '__main__':
    src = sys.argv[1]
    out = 'src/SlideHawk.Desktop/Assets/Fonts'
    build(src, 'Regular', 'SlideHawk Icons', out)
    build(src, 'Filled', 'SlideHawk Icons Filled', out)
    write_constants('src/SlideHawk.Desktop/Models/Ic.cs')
