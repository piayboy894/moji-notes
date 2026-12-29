import { useEffect, useRef, useState } from 'react'
import { flushSync } from 'react-dom'
import { EditorContent, type Editor } from '@tiptap/react'
import {
  FloatingPortal, autoUpdate, flip, offset, safePolygon, shift,
  useClick, useDismiss, useFloating, useHover, useInteractions, useListNavigation,
} from '@floating-ui/react'
import { Button } from '@/components/tiptap-ui-primitive/button'
import {
  DropdownMenu, DropdownMenuContent, DropdownMenuItem, DropdownMenuTrigger,
} from '@/components/tiptap-ui-primitive/dropdown-menu'
import { versionClipboardText } from './list-clipboard'
import { TrashIcon } from '@/components/tiptap-icons/trash-icon'
import { addVersion, deleteVersion, jumpToVersion, renameVersion, versionLabel, type PageState } from './native'

export function VersionNavigation({ state, compact }: { state: PageState, compact: boolean }) {
  const [open, setOpen] = useState(false)
  const { refs, floatingStyles, context } = useFloating({
    open, onOpenChange: setOpen, placement: 'bottom-end',
    middleware: [offset(4), flip(), shift({ padding: 8 })], whileElementsMounted: autoUpdate,
  })
  const hover = useHover(context, { mouseOnly: true, delay: { open: 160, close: 80 }, handleClose: safePolygon() })
  const click = useClick(context)
  const dismiss = useDismiss(context)
  const buttons = useRef<(HTMLButtonElement | null)[]>([])
  const [activeIndex, setActiveIndex] = useState<number | null>(null)
  const navigation = useListNavigation(context, {
    listRef: buttons, activeIndex, onNavigate: setActiveIndex, loop: true, focusItemOnHover: false,
  })
  const { getReferenceProps, getFloatingProps, getItemProps } = useInteractions([hover, click, dismiss, navigation])
  useEffect(() => { if (!state.editable) setOpen(false) }, [state.editable])
  return <>
    <Button ref={refs.setReference} type="button" data-style="ghost" aria-label="版本导航" tabIndex={-1} title="版本导航"
      aria-expanded={open} aria-controls={open ? 'version-navigation' : undefined}
      {...getReferenceProps()}>
      <svg aria-hidden="true" className="tiptap-button-icon" width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.7">
        <rect x="3" y="4" width="18" height="16" rx="2" /><path d="M10 4v16m3-11h5m-5 4h5" />
      </svg>
      {!compact && "导航"}
    </Button>
    {open && <FloatingPortal>
      <nav id="version-navigation" aria-label="版本导航" className="moji-version-nav"
        ref={refs.setFloating} style={floatingStyles} {...getFloatingProps()}>
        {state.pages.map((page, index) => <button type="button" key={page.instanceId}
          ref={button => { buttons.current[index] = button }} {...getItemProps()}
          tabIndex={activeIndex === index ? 0 : -1}
          aria-current={page === state.active ? 'page' : undefined}
          onClick={() => { setOpen(false); jumpToVersion(page) }}>{versionLabel(page, index)}</button>)}
      </nav>
    </FloatingPortal>}
  </>
}

function PencilIcon() {
  return <svg aria-hidden="true" viewBox="0 0 24 24" stroke="currentColor" strokeWidth="1.8"
    fill="none" strokeLinecap="round" strokeLinejoin="round">
    <path d="m4 16 12-12a2.8 2.8 0 0 1 4 4L8 20l-5 1 1-5Zm10-10 4 4" />
  </svg>
}

function VersionHeader({ page, index, state }: { page: Editor, index: number, state: PageState }) {
  const { editable } = state
  const label = versionLabel(page, index)
  const [draft, setDraft] = useState<string | null>(null)
  const original = useRef(label)
  const input = useRef<HTMLInputElement>(null)
  const lastTap = useRef(-Infinity)
  const editing = editable && draft !== null
  useEffect(() => { if (editing) { input.current?.focus(); input.current?.select() } }, [editing])
  useEffect(() => { if (!editable) setDraft(null) }, [editable])
  function start() { original.current = label; setDraft(label) }
  function save(value: string) { renameVersion(page, value.trim() === '版本 ' + (index + 1) ? '' : value) }
  return <header className="moji-sheet-header">
    <h2 id={'version-heading-' + index}>
      {editing ? <input ref={input} aria-label="版本名称" value={draft} onChange={event => {
        setDraft(event.target.value)
        save(event.target.value)
      }} onBlur={() => setDraft(null)} onKeyDown={event => {
        if (event.nativeEvent.isComposing || event.keyCode === 229) return
        if (event.key === 'Escape') save(original.current)
        if (event.key === 'Enter' || event.key === 'Escape') {
          event.preventDefault()
          setDraft(null)
        }
      }} /> : editable ? <button type="button" className="moji-version-name" title="双击修改版本名称"
        onDoubleClick={start} onClick={event => {
          if (event.detail === 0 || (event.target as Element).closest('svg')) start()
        }}
        onPointerUp={event => {
          if (event.pointerType !== 'touch') return
          if (event.timeStamp - lastTap.current < 350) start()
          lastTap.current = event.timeStamp
        }}>{label}
        <PencilIcon />
      </button> : label}
    </h2>
    {editable && <div className="moji-version-actions">
      <CopyVersionButton page={page} label={label} />
      <VersionMenu page={page} label={label} rename={start} canDelete={state.pages.length > 1} />
    </div>}
  </header>
}

// Older WebViews may not expose the async Clipboard API. Intercept only our
// own copy event without moving focus to a hidden input or selecting the page.
async function writeVersion(text: string) {
  if (navigator.clipboard?.writeText) return navigator.clipboard.writeText(text)
  let written = false
  function copy(event: ClipboardEvent) {
    if (!event.clipboardData) return
    event.stopImmediatePropagation()
    event.preventDefault()
    event.clipboardData.setData('text/plain', text)
    written = true
  }
  document.addEventListener('copy', copy, true)
  try {
    if (!document.execCommand('copy') || !written) throw new Error('Clipboard unavailable')
  } finally {
    document.removeEventListener('copy', copy, true)
  }
}

function CopyVersionButton({ page, label }: { page: Editor, label: string }) {
  const [status, setStatus] = useState('')
  const timer = useRef<number>()
  useEffect(() => () => window.clearTimeout(timer.current), [])
  function feedback(message: string) {
    setStatus(message)
    window.clearTimeout(timer.current)
    timer.current = window.setTimeout(() => setStatus(''), 1600)
  }
  async function copy() {
    const text = versionClipboardText(page.view)
    if (!text.trim()) return feedback('暂无内容')
    try {
      await writeVersion(text)
      feedback('已复制')
    } catch {
      feedback('复制失败')
    }
  }
  const copied = status === '已复制'
  return <button type="button" className="moji-copy-version" title="复制此版本的正文" aria-label={'复制版本：' + label}
    data-copied={copied} onMouseDown={event => event.preventDefault()} onClick={copy}>
    <svg aria-hidden="true" viewBox="0 0 24 24" stroke="currentColor" strokeWidth="1.8"
      fill="none" strokeLinecap="round" strokeLinejoin="round">
      {copied ? <path d="m5 12 4 4L19 6" /> : <>
        <rect x="8" y="8" width="13" height="13" rx="2" />
        <path d="M15 5V4a1 1 0 0 0-1-1H5a2 2 0 0 0-2 2v9a1 1 0 0 0 1 1h1" />
      </>}
    </svg>
    <span role="status">{status || '复制'}</span>
  </button>
}

function insertVersion(source?: Editor) {
  let page: Editor | undefined
  flushSync(() => { page = addVersion(source) })
  if (page) jumpToVersion(page)
}

function VersionMenu({ page, label, rename, canDelete }: {
  page: Editor, label: string, rename: () => void, canDelete: boolean
}) {
  const trigger = useRef<HTMLButtonElement>(null)
  const dialog = useRef<HTMLDialogElement>(null)
  const action = useRef<'rename' | 'duplicate' | 'delete' | null>(null)
  function remove() {
    dialog.current?.close()
    let next: Editor | undefined
    flushSync(() => { next = deleteVersion(page) })
    if (next) jumpToVersion(next)
  }
  return <>
    <DropdownMenu>
      <DropdownMenuTrigger ref={trigger} className="moji-version-more" aria-label={'更多操作：' + label} title="更多操作">
        <svg aria-hidden="true" viewBox="0 0 24 24" fill="currentColor">
          <circle cx="5" cy="12" r="1.8" /><circle cx="12" cy="12" r="1.8" /><circle cx="19" cy="12" r="1.8" />
        </svg>
      </DropdownMenuTrigger>
      <DropdownMenuContent portal className="moji-version-menu" align="end" collisionPadding={8} hideWhenDetached
        onCloseAutoFocus={event => {
          // Let the menu release focus before opening an input or a modal dialog.
          const selected = action.current
          action.current = null
          if (!selected || !trigger.current?.isConnected) return
          event.preventDefault()
          if (selected === 'rename') rename()
          if (selected === 'duplicate') insertVersion(page)
          if (selected === 'delete') dialog.current?.showModal()
        }}>
        <DropdownMenuItem onSelect={() => { action.current = 'rename' }}><PencilIcon />重命名</DropdownMenuItem>
        <DropdownMenuItem onSelect={() => { action.current = 'duplicate' }}>
          <svg aria-hidden="true" viewBox="0 0 24 24" stroke="currentColor" strokeWidth="1.8" fill="none" strokeLinecap="round">
            <rect x="8" y="8" width="13" height="13" rx="2" />
            <path d="M15 5V4a1 1 0 0 0-1-1H5a2 2 0 0 0-2 2v9a1 1 0 0 0 1 1h1M12 14.5h5m-2.5-2.5v5" />
          </svg>创建副本
        </DropdownMenuItem>
        {canDelete && <DropdownMenuItem className="moji-delete-version" onSelect={() => { action.current = 'delete' }}>
          <TrashIcon aria-hidden="true" />删除版本
        </DropdownMenuItem>}
      </DropdownMenuContent>
    </DropdownMenu>
    {canDelete && <dialog className="moji-delete-dialog" ref={dialog} aria-label={'删除“' + label + '”？'}
      onClose={() => trigger.current?.focus({ preventScroll: true })}>
      <p>删除“{label}”？</p>
      <div>
        <button type="button" onClick={() => dialog.current?.close()}>取消</button>
        <button type="button" className="confirm" onClick={remove}>删除</button>
      </div>
    </dialog>}
  </>
}

export function VersionSheets({ state, primary }: { state: PageState, primary: Editor | null }) {
  const pages = state.pages.length ? state.pages : primary ? [primary] : []
  return <div className={state.prompt ? 'moji-version-stack' : 'moji-plain-body'}>
    {pages.map((page, index) => <section className={state.prompt ? 'moji-version-sheet' : 'moji-plain-body'} key={page.instanceId}
      data-current={state.prompt && page === state.active ? true : undefined}
      aria-labelledby={state.prompt ? 'version-heading-' + index : undefined}>
      {state.prompt && <VersionHeader key={state.session} page={page} index={index} state={state} />}
      <EditorContent editor={page} role="presentation" className="simple-editor-content" />
    </section>)}
    {state.prompt && state.editable && <button type="button" className="moji-add-version" onClick={() => insertVersion()}>
      <span aria-hidden="true">＋</span> 添加版本
    </button>}
  </div>
}
