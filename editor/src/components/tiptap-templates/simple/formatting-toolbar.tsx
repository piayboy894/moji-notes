import { useEffect, useLayoutEffect, useRef, useState, type KeyboardEvent } from "react"
import { closeHistory } from "@tiptap/pm/history"
import { useTiptapEditor } from "@/hooks/use-tiptap-editor"
import { Button } from "@/components/tiptap-ui-primitive/button"
import { Popover, PopoverContent, PopoverTrigger } from "@/components/tiptap-ui-primitive/popover"
import { Toolbar, ToolbarSeparator } from "@/components/tiptap-ui-primitive/toolbar"
import { HeadingDropdownMenu } from "@/components/tiptap-ui/heading-dropdown-menu"
import { ImageUploadButton } from "@/components/tiptap-ui/image-upload-button"
import { ListDropdownMenu } from "@/components/tiptap-ui/list-dropdown-menu"
import { BlockquoteButton } from "@/components/tiptap-ui/blockquote-button"
import { CodeBlockButton } from "@/components/tiptap-ui/code-block-button"
import { ColorHighlightPopover } from "@/components/tiptap-ui/color-highlight-popover"
import { LinkPopover } from "@/components/tiptap-ui/link-popover"
import { MarkButton, getFormattedMarkName } from "@/components/tiptap-ui/mark-button"
import { TextAlignButton, textAlignLabels } from "@/components/tiptap-ui/text-align-button"
import { UndoRedoButton } from "@/components/tiptap-ui/undo-redo-button"
import { HighlighterIcon } from "@/components/tiptap-icons/highlighter-icon"
import { LinkIcon } from "@/components/tiptap-icons/link-icon"
import { VersionNavigation } from "@/version-sheets"
import type { PageState } from "@/native"
import "./formatting-toolbar.scss"

// Measure the actual toolbar. The floating full-screen bar shares its width
// with native actions and the prompt editor reserves space for navigation.
function layout(width: number, prompt: boolean) {
  const available = width - (prompt ? 44 : 0)
  return {
    compact: available < 594,
    labels: available >= 672,
    redo: available >= 362,
    highlight: available >= 404,
    link: available >= 448,
    italic: available >= 492,
    underline: available >= 536,
  }
}

function ClearStyles() {
  const { editor } = useTiptapEditor()
  if (!editor) return null
  const { doc, schema, selection: { from, to, empty } } = editor.state
  // Keep links functional and leave paragraph structure and prompt fields intact.
  const marks = ["bold", "italic", "underline", "strike", "code", "superscript", "subscript", "highlight"]
    .map(name => schema.marks[name])
    .filter(mark => empty ? editor.isActive(mark.name) : doc.rangeHasMark(from, to, mark))

  function clear() {
    editor?.chain().focus().command(({ tr }) => {
      closeHistory(tr)
      for (const mark of marks) {
        if (empty) tr.removeStoredMark(mark)
        else tr.removeMark(from, to, mark)
      }
      return true
    }).run()
  }

  return <Button type="button" data-style="ghost" disabled={!marks.length} onClick={clear}>
    <svg aria-hidden="true" className="tiptap-button-icon" viewBox="0 0 24 24"
      fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round">
      <path d="m3 13 10-10a2 2 0 0 1 3 0l5 5a2 2 0 0 1 0 3L11 21H8l-5-5a2 2 0 0 1 0-3ZM8 8l8 8m-5 5h10" />
    </svg>
    清除文字样式
  </Button>
}

// The panel retains normal button and Tab behavior. Arrows also follow the grid.
function moveInPanel(event: KeyboardEvent<HTMLDivElement>) {
  const panel = event.currentTarget
  if (!panel.contains(event.target as Node)) return
  const buttons = Array.from(panel.querySelectorAll<HTMLButtonElement>("button:enabled"))
  const index = buttons.indexOf(event.target as HTMLButtonElement)
  if (index < 0) return
  const step = { ArrowLeft: -1, ArrowRight: 1, ArrowUp: -2, ArrowDown: 2 }[event.key]
  const target = event.key === "Home" ? 0 : event.key === "End" ? buttons.length - 1
    : step ? (index + step + buttons.length) % buttons.length : undefined
  if (target === undefined) return
  event.preventDefault()
  buttons[target].focus()
}

function MoreFormats({ tools, disabled }: { tools: ReturnType<typeof layout>, disabled: boolean }) {
  const [open, setOpen] = useState(false)
  const item = { tabIndex: 0, showTooltip: false }
  const marks = [
    ...(!tools.italic ? ["italic" as const] : []),
    ...(!tools.underline ? ["underline" as const] : []),
    "strike", "code", "superscript", "subscript",
  ] as const

  return <Popover open={open && !disabled} onOpenChange={setOpen}>
    <PopoverTrigger asChild>
      <Button data-style="ghost" type="button" aria-label="更多格式" tooltip="更多格式"
        disabled={disabled} tabIndex={-1}>
        <svg aria-hidden="true" className="tiptap-button-icon" viewBox="0 0 24 24" fill="currentColor">
          <circle cx="4" cy="12" r="1.9" /><circle cx="12" cy="12" r="1.9" /><circle cx="20" cy="12" r="1.9" />
        </svg>
        {tools.labels && "更多"}
      </Button>
    </PopoverTrigger>
    <PopoverContent aria-label="更多格式" className="moji-more-formats" align="end" collisionPadding={8}
      onKeyDown={moveInPanel} onClick={event => {
        if ((event.target as HTMLElement).closest("button:not([aria-haspopup])")) setOpen(false)
      }}
      onCloseAutoFocus={event => {
        if (document.activeElement?.closest(".tiptap")) event.preventDefault()
      }}>
      <section aria-label="文字样式">
        <h3>文字样式</h3>
        {marks.map(mark => <MarkButton key={mark} type={mark} text={getFormattedMarkName(mark)} {...item} />)}
        {!tools.highlight && <ColorHighlightPopover {...item}><HighlighterIcon className="tiptap-button-icon" />高亮</ColorHighlightPopover>}
        {!tools.link && <LinkPopover {...item} autoOpenOnLinkActive={false}><LinkIcon className="tiptap-button-icon" />链接</LinkPopover>}
      </section>
      <section aria-label="段落">
        <h3>段落</h3>
        {(["left", "center", "right", "justify"] as const).map(align =>
          <TextAlignButton key={align} align={align} text={textAlignLabels[align]} {...item} />)}
        <CodeBlockButton text="代码块" {...item} />
        {!tools.redo && <UndoRedoButton action="redo" text="重做" {...item} />}
      </section>
      <ClearStyles />
    </PopoverContent>
  </Popover>
}

export function FormattingToolbar({ state, editingField }: { state: PageState, editingField: boolean }) {
  const ref = useRef<HTMLDivElement>(null)
  const [width, setWidth] = useState(window.innerWidth)
  const tools = layout(width, state.prompt)
  const inactive = editingField ? { disabled: true } : {}

  useLayoutEffect(() => {
    const bar = ref.current!
    const measure = () => setWidth(bar.clientWidth)
    const observer = new ResizeObserver(measure)
    observer.observe(bar)
    measure()
    return () => observer.disconnect()
  }, [])

  useEffect(() => {
    function focusToolbar(event: globalThis.KeyboardEvent) {
      if (event.defaultPrevented || event.isComposing || event.key !== "F10" || !event.altKey ||
        event.shiftKey || event.ctrlKey || event.metaKey || !state.active || event.target !== state.active.view.dom) return
      event.preventDefault()
      ref.current?.focus()
    }
    document.addEventListener("keydown", focusToolbar)
    return () => document.removeEventListener("keydown", focusToolbar)
  }, [state.active])

  return <div className="moji-toolbar-row">
    <Toolbar ref={ref} aria-label="格式工具栏" aria-keyshortcuts="Alt+F10" data-compact={tools.compact}
      onKeyDown={event => {
        if (event.key === "Escape" && event.currentTarget.contains(event.target as Node)) {
          event.preventDefault()
          state.active?.commands.focus()
        }
      }}>
      <HeadingDropdownMenu {...inactive} levels={[1, 2, 3, 4]} portal />
      <ToolbarSeparator />
      <MarkButton {...inactive} type="bold" />
      {tools.italic && <MarkButton {...inactive} type="italic" />}
      {tools.underline && <MarkButton {...inactive} type="underline" />}
      {tools.highlight && <ColorHighlightPopover {...inactive} />}
      <ToolbarSeparator />
      <ListDropdownMenu {...inactive} portal />
      <BlockquoteButton {...inactive} />
      {tools.link && <LinkPopover {...inactive} autoOpenOnLinkActive={false} />}
      <ImageUploadButton {...inactive} text={tools.labels ? "图片" : undefined} />
      {state.prompt && <VersionNavigation state={state} compact={!tools.labels} />}
      <MoreFormats tools={tools} disabled={!state.editable || editingField} />
      <span className="moji-toolbar-spacer" />
      <ToolbarSeparator />
      <UndoRedoButton action="undo" />
      {tools.redo && <UndoRedoButton action="redo" />}
    </Toolbar>
  </div>
}
