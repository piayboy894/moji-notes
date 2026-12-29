import { test, expect } from '@playwright/test'

test('Windows focus mode floats the tools without moving the selection or replacing the document', async ({ page }, info) => {
  test.skip(info.project.name !== 'desktop', 'The desktop host controls window placement')
  await page.addInitScript(() => {
    const w = window as any
    w.actions = []
    w.chrome ??= {}
    w.chrome.webview = {
      postMessage(message: any) { if (message.type === 'action') w.actions.push(message.action) },
      addEventListener(_: string, handler: any) { w.host = handler },
    }
  })
  await page.goto('/')
  await page.waitForFunction(() => !!(window as any).MojiEditor?.editor)
  const send = (command: string, value: object) => page.evaluate(({ command, value }) =>
    (window as any).host({ data: { protocol: 'moji', request: 'focus-test', command, value } }), { command, value })
  const actions = () => page.evaluate(() => (window as any).actions)
  const settings = { id: 'full', session: 'one', theme: 'light', fontSize: 20, variables: [],
    shortcuts: { focus: 'F11' }, defaults: { focus: 'F11' } }
  await send('load', { ...settings, content: '保留本段文字' })
  const button = (name: string) => page.getByRole('button', { name, exact: true })
  const body = page.getByRole('textbox', { name: '笔记正文' })
  await body.press('Control+a')
  const before = await page.evaluate(() => {
    const w = window as any
    w.original = w.MojiEditor.editor
    return w.original.state.selection.toJSON()
  })
  await page.keyboard.press('F11')
  expect(await actions()).toEqual(['toggleFocus'])
  await send('configure', { focusMode: true })
  await expect(button('退出全屏')).toBeInViewport()
  const screen = { x: 0, y: 0, ...page.viewportSize() }
  expect(await body.boundingBox()).toEqual(screen)
  await button('展开格式工具栏').click()
  expect(await body.boundingBox()).toEqual(screen)
  await button('标题').click()
  await expect(page.getByRole('menuitem', { name: '正文' })).toBeInViewport()
  await page.keyboard.press('Escape')
  await expect(page.getByRole('menu')).toBeHidden()
  expect(await actions()).toEqual(['toggleFocus'])
  await button('加粗').click()
  await expect(body.locator('strong')).toHaveText('保留本段文字')
  await button('更多操作').click()
  await button('退出全屏').click()
  expect(await actions()).toEqual(['toggleFocus', 'recordMenu', 'exitFocus'])
  await send('configure', { focusMode: false })
  await expect(button('退出全屏')).toHaveCount(0)
  await expect(page.getByRole('toolbar')).toBeInViewport()
  expect(await page.evaluate(() => {
    const w = window as any
    return w.original === w.MojiEditor.editor && w.original.state.selection.toJSON()
  })).toEqual(before)
  await button('撤销').click()
  await expect(body.locator('strong')).toHaveCount(0)

  await send('load', { ...settings, session: 'two', content: '受众', prompt: true, focusMode: true })
  await body.press('Control+a')
  await button('转化为变量').click()
  await expect(page.locator('.moji-variable-content')).toBeFocused()
  await page.keyboard.press('Escape')
  expect(await actions()).toEqual(['toggleFocus', 'recordMenu', 'exitFocus', 'exitFocus'])

  await send('load', { ...settings, session: 'three', content: '读到这里\n'.repeat(60) + '最后一行', focusMode: true })
  const bar = page.getByRole('group', { name: '全屏工具' })
  await body.press('Control+End')
  await page.keyboard.insertText('继续输入')
  await expect.poll(async () => (await bar.boundingBox())!.y).toBeLessThan(screen.height! / 2)
  await page.keyboard.press('Enter')
  await expect(body.locator('p').last()).toBeEmpty()
  await expect.poll(async () => (await bar.boundingBox())!.y).toBeLessThan(screen.height! / 2)
  await page.keyboard.press('Control+Home')
  await expect.poll(async () => (await bar.boundingBox())!.y).toBeGreaterThan(screen.height! / 2)
  await expect(body.locator('p').first()).toBeInViewport()
  // The floating surface must not resize the document or animate when motion is off.
  const viewport = page.locator('.simple-editor-wrapper')
  const documentHeight = (await body.boundingBox())!.height
  await page.emulateMedia({ reducedMotion: 'reduce' })
  const toggle = bar.locator('button[aria-expanded]').first()
  if (await toggle.getAttribute('aria-expanded') === 'true') await toggle.click()
  await button('展开格式工具栏').click()
  expect(await bar.evaluate(el => getComputedStyle(el).animationName)).toBe('none')
  await button('标题').click()
  expect(await page.getByRole('menu').evaluate(el => getComputedStyle(el).animationName)).toBe('none')
  await page.keyboard.press('Escape')
  await expect(page.getByRole('menu')).toBeHidden()
  expect(await viewport.boundingBox()).toEqual(screen)
  expect((await body.boundingBox())!.height).toBe(documentHeight)
})
