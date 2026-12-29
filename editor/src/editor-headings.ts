import { Extension, type Editor } from '@tiptap/core'
import { closeHistory } from '@tiptap/pm/history'
import type { Node } from '@tiptap/pm/model'
import { NodeSelection } from '@tiptap/pm/state'

// Zero is normal text, matching the editor's Mod-Alt-0 shortcut.
const levels = [0, 1, 2, 3, 4, 5, 6] as const
export type TextLevel = typeof levels[number]

export function headingSelection(editor: Editor | null) {
  const blocks: { node: Node, pos: number, level: TextLevel }[] = []
  if (editor?.isEditable) {
    const { selection, doc, schema } = editor.state
    const { heading, paragraph } = schema.nodes
    if (!(selection instanceof NodeSelection) || selection.node.isTextblock) {
      doc.nodesBetween(selection.from, selection.to, (node, pos, parent, index) => {
        if (!node.isTextblock) return
        // List and task items require a leading paragraph. Never unwrap their container.
        if (node.type === heading || (node.type === paragraph &&
          (parent === doc || parent?.canReplaceWith(index, index + 1, heading)))) {
          blocks.push({ node, pos, level: node.attrs.level ?? 0 })
        }
        return false
      })
    }
  }
  const first = blocks[0]?.level
  const activeLevel = blocks.every(block => block.level === first) ? first : undefined
  return { blocks, activeLevel }
}

export function toggleHeading(editor: Editor, level: TextLevel) {
  const { blocks, activeLevel } = headingSelection(editor)
  if (!blocks.length) return false
  const target = level === activeLevel ? 0 : level
  const { heading, paragraph } = editor.schema.nodes

  return editor.chain().focus().command(({ tr }) => {
    if (target === activeLevel) return true
    closeHistory(tr)
    // Both node types contain inline content. Only the wrapper changes, so all
    // positions remain valid and each paragraph keeps its own alignment.
    for (const block of blocks) {
      if (block.level === target) continue
      const attrs = target ? { ...block.node.attrs, level: target } : block.node.attrs
      tr.setNodeMarkup(block.pos, target ? heading : paragraph, attrs)
    }
    if (editor.state.storedMarks) tr.setStoredMarks(editor.state.storedMarks)
    return true
  }).run()
}

export const EditorHeadings = Extension.create({
  name: 'editorHeadings',
  priority: 1100,
  addKeyboardShortcuts() {
    return Object.fromEntries(levels.map(level => [`Mod-Alt-${level}`, () => {
      toggleHeading(this.editor, level)
      // Consume unsupported selections too. StarterKit's fallback can lift lists.
      return true
    }]))
  },
})
