import * as React from "react"
import { Separator } from "@/components/tiptap-ui-primitive/separator"
import "@/components/tiptap-ui-primitive/toolbar/toolbar.scss"
import { cn } from "@/lib/tiptap-utils"

type BaseProps = React.HTMLAttributes<HTMLDivElement>

interface ToolbarProps extends BaseProps {
  variant?: "floating" | "fixed"
}

// A single Tab stop, with native button activation. Resolve enabled items on
// demand so disabled history actions and a resized toolbar never steal focus.
function enabledButtons(toolbar: HTMLDivElement) {
  return Array.from(toolbar.querySelectorAll<HTMLButtonElement>("button:enabled"))
}

export const Toolbar = React.forwardRef<HTMLDivElement, ToolbarProps>(
  ({ children, className, variant = "fixed", onKeyDown, ...props }, ref) => (
    <div
      ref={ref}
      role="toolbar"
      tabIndex={0}
      data-variant={variant}
      className={cn("tiptap-toolbar", className)}
      onFocus={event => {
        const bar = event.currentTarget
        if (!bar.contains(event.target as Node)) return
        if (event.currentTarget === event.target) enabledButtons(bar)[0]?.focus()
        else bar.tabIndex = -1
      }}
      onBlur={event => {
        if (!event.currentTarget.contains(event.relatedTarget)) event.currentTarget.tabIndex = 0
      }}
      onKeyDown={event => {
        const bar = event.currentTarget
        // Popovers use a portal and own their keyboard interaction.
        if (event.defaultPrevented || !bar.contains(event.target as Node)) return
        onKeyDown?.(event)
        if (!["ArrowRight", "ArrowLeft", "Home", "End"].includes(event.key)) return
        const buttons = enabledButtons(bar)
        if (!buttons.length) return
        event.preventDefault()
        const index = buttons.indexOf(event.target as HTMLButtonElement)
        const step = event.key === "ArrowRight" ? 1 : -1
        const next = event.key === "Home" ? 0 : event.key === "End" ? buttons.length - 1
          : (index + step + buttons.length) % buttons.length
        buttons[next].focus()
      }}
      {...props}
    >
      {children}
    </div>
  )
)
Toolbar.displayName = "Toolbar"

export const ToolbarGroup = React.forwardRef<HTMLDivElement, BaseProps>(
  ({ children, className, ...props }, ref) => (
    <div
      ref={ref}
      role="group"
      className={cn("tiptap-toolbar-group", className)}
      {...props}
    >
      {children}
    </div>
  )
)
ToolbarGroup.displayName = "ToolbarGroup"

export const ToolbarSeparator = React.forwardRef<HTMLDivElement, BaseProps>(
  ({ ...props }, ref) => (
    <Separator ref={ref} orientation="vertical" decorative {...props} />
  )
)
ToolbarSeparator.displayName = "ToolbarSeparator"
