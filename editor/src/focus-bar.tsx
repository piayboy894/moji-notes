import { useEffect, useLayoutEffect, useRef, useState, type ReactNode } from 'react'
import { useEditorState, type Editor } from '@tiptap/react'
import { ChevronDownIcon } from '@/components/tiptap-icons/chevron-down-icon'
import { requestWindowAction, type PageState } from './native'
import { convertVariable, selectedVariableName } from './prompt-field'
import './focus-bar.scss'

function VariableButton({ editor }: { editor: Editor }) {
  const canConvert = useEditorState({
    editor, selector: ({ editor }) => editor.isEditable && !!selectedVariableName(editor),
  })
  return <button type="button" className="moji-focus-action" disabled={!canConvert}
    onMouseDown={event => event.preventDefault()} onClick={() => convertVariable(editor)}>
    转化为变量
  </button>
}

// Move the controls instead of scrolling the document beneath a user's selection.
function useAvoidCaret() {
  const ref = useRef<HTMLDivElement>(null)
  useLayoutEffect(() => {
    const bar = ref.current!
    const viewport = bar.parentElement!.querySelector('.simple-editor-wrapper')!
    function place() {
      const selection = document.getSelection()
      if (!selection?.focusNode || !viewport.contains(selection.focusNode)) return
      const caret = document.createRange()
      caret.setStart(selection.focusNode, selection.focusOffset)
      caret.collapse(true)
      // Chromium returns a zero rectangle on the empty line after Enter.
      const next = selection.focusNode.childNodes[selection.focusOffset]
      if (next instanceof HTMLBRElement) caret.selectNode(next)
      const rect = caret.getBoundingClientRect()
      // Protect the whole line even when the caret is to the right of the bar.
      const nearBottom = rect.bottom > window.innerHeight - bar.offsetHeight - 24 && rect.top < window.innerHeight
      if (nearBottom) bar.dataset.position = 'top'
      else delete bar.dataset.position
    }
    const observer = new ResizeObserver(place)
    observer.observe(bar)
    document.addEventListener('selectionchange', place)
    viewport.addEventListener('scroll', place, { passive: true })
    window.addEventListener('resize', place)
    return () => {
      observer.disconnect()
      document.removeEventListener('selectionchange', place)
      viewport.removeEventListener('scroll', place)
      window.removeEventListener('resize', place)
    }
  }, [])
  return ref
}

export function FocusBar({ state, children }: { state: PageState, children: ReactNode }) {
  const [expanded, setExpanded] = useState(false)
  const ref = useAvoidCaret()
  useEffect(() => {
    const editor = state.active
    if (editor && !editor.view.dom.contains(document.activeElement)) editor.view.focus()
    function onKeyDown(event: KeyboardEvent) {
      if (event.isComposing || event.defaultPrevented) return
      if (event.key === 'F10' && event.altKey && !event.shiftKey && !event.ctrlKey && !event.metaKey &&
        editor && event.target === editor.view.dom) {
        event.preventDefault()
        setExpanded(true)
        requestAnimationFrame(() => ref.current?.querySelector<HTMLElement>('[role="toolbar"]')?.focus())
        return
      }
      // ProseMirror can mistake a native jump to the start immediately after
      // gaining focus for a browser selection reset. Make an explicit transaction.
      if (event.key === 'Home' && event.ctrlKey && !event.altKey && !event.shiftKey &&
        editor && event.target === editor.view.dom) {
        event.preventDefault()
        editor.chain().setTextSelection(0).scrollIntoView().run()
        return
      }
      if (event.key !== 'Escape' || event.repeat) return
      if (document.querySelector('dialog[open], .tiptap-dropdown-menu, .tiptap-popover, .moji-version-nav')) return
      event.preventDefault()
      requestWindowAction('exitFocus')
    }
    window.addEventListener('keydown', onKeyDown)
    return () => window.removeEventListener('keydown', onKeyDown)
  }, [state.active, ref])

  const label = expanded ? '收起格式工具栏' : '展开格式工具栏'
  return <div ref={ref} role="group" aria-label="全屏工具" className="moji-focus-bar" data-expanded={expanded}>
    <button type="button" className="moji-focus-action" aria-label={label} title={label}
      aria-expanded={expanded} onMouseDown={event => event.preventDefault()} onClick={() => setExpanded(!expanded)}>
      {expanded ? <ChevronDownIcon aria-hidden="true" /> : <>
        <svg aria-hidden="true" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round">
          <path d="M4 7V4h16v3M12 4v16m-4 0h8" />
        </svg>格式
      </>}
    </button>
    {expanded && children}
    {state.prompt && state.active && <VariableButton editor={state.active} />}
    <button type="button" className="moji-focus-action" title="更多操作" aria-label="更多操作"
      aria-haspopup="menu" onMouseDown={event => event.preventDefault()} onClick={() => requestWindowAction('recordMenu')}>
      <svg aria-hidden="true" viewBox="0 0 24 24" fill="currentColor">
        <circle cx="5" cy="12" r="1.8" /><circle cx="12" cy="12" r="1.8" /><circle cx="19" cy="12" r="1.8" />
      </svg>
    </button>
    <span className="moji-focus-divider" />
    <button type="button" className="moji-focus-action" aria-label="退出全屏" title="退出全屏 (Esc)"
      onMouseDown={event => event.preventDefault()} onClick={() => requestWindowAction('exitFocus')}>
      <svg aria-hidden="true" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round">
        <path d="M9 3v6H3m12-6v6h6M3 15h6v6m6 0v-6h6" />
      </svg><span>退出全屏</span>
    </button>
  </div>
}
