"use client"

import * as React from "react"
import { EditorContext, useEditor } from "@tiptap/react"

import { ImageBackgroundMenu } from "@/image-background"
import { editorOptions } from "@/editor-options"
import { VersionSheets } from "@/version-sheets"
import { FormattingToolbar } from "./formatting-toolbar"
import { FocusBar } from "@/focus-bar"

// --- Tiptap Node ---
import "@/components/tiptap-node/blockquote-node/blockquote-node.scss"
import "@/components/tiptap-node/code-block-node/code-block-node.scss"
import "@/components/tiptap-node/horizontal-rule-node/horizontal-rule-node.scss"
import "@/components/tiptap-node/list-node/list-node.scss"
import "@/components/tiptap-node/image-node/image-node.scss"
import "@/components/tiptap-node/heading-node/heading-node.scss"
import "@/components/tiptap-node/paragraph-node/paragraph-node.scss"

// --- Components ---
import { bindEditor, editorMounted, getPageState, subscribePages } from "@/native"

// --- Styles ---
import "@/components/tiptap-templates/simple/simple-editor.scss"

export function SimpleEditor() {
  const [editingField,setEditingField]=React.useState(false)
  React.useEffect(()=>{const update=()=>setEditingField(!!document.activeElement?.closest('.moji-variable-input'));document.addEventListener('focusin',update);document.addEventListener('focusout',update);window.addEventListener('moji-document',update);return()=>{document.removeEventListener('focusin',update);document.removeEventListener('focusout',update);window.removeEventListener('moji-document',update)}},[])
  const primary = useEditor({
    ...editorOptions(),
    immediatelyRender: false,
    shouldRerenderOnTransaction: false,
    onCreate: ({ editor }) => bindEditor(editor),
  })
  const state = React.useSyncExternalStore(subscribePages, getPageState)
  const editor = state.active || primary

  const toolbar = <FormattingToolbar key={state.session} state={state} editingField={editingField} />

  return (
    <div className="moji-editor-shell">
      <EditorContext.Provider value={{ editor }}>
        {state.focusMode ? <FocusBar key={state.session} state={state}>{toolbar}</FocusBar> : toolbar}

        {primary && <ImageBackgroundMenu editor={primary} onReady={() => editorMounted(primary)} />}
        {state.pages.filter(page => page !== primary).map(page => <ImageBackgroundMenu key={page.instanceId} editor={page} />)}
        <div className={state.prompt ? "simple-editor-wrapper moji-prompt-editor" : "simple-editor-wrapper"}
          onScroll={({ currentTarget }) => currentTarget.parentElement?.toggleAttribute("data-scrolled", currentTarget.scrollTop > 1)}>
          <VersionSheets state={state} primary={primary} />
        </div>
      </EditorContext.Provider>
    </div>
  )
}
