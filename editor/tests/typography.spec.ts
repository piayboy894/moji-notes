import { expect, test, type Page } from '@playwright/test'

async function load(page: Page, html: string, prompt = false) {
  await page.goto('/')
  await page.waitForFunction(() => !!(window as any).MojiEditor?.editor)
  await page.evaluate(payload => (window as any).MojiEditor.load(payload), {
    id: 'typography', content: '<!--moji:tiptap:2-->' + html, prompt,
    theme: 'light', fontSize: 24, variables: [], shortcuts: {}, defaults: {},
  })
  await expect(page.locator('.tiptap').first()).toBeVisible()
}

const snapshot = (page: Page) => page.evaluate(() => (window as any).MojiEditor.snapshot())

async function choose(page: Page, label: string) {
  await page.getByRole('button', { name: '标题', exact: true }).click()
  await page.getByRole('menuitem', { name: label, exact: true }).click()
  await expect(page.getByRole('menu')).toBeHidden()
}

test('all prompt sheets inherit the configured size on load and live resize', async ({ page }) => {
  await load(page,
    '<section data-moji-version="true"><p>开头</p><p>第二段 <code>inline</code></p>' +
    '<blockquote><p>引用</p><p>续段</p></blockquote><ul><li><p>列表</p></li></ul>' +
    '<pre><code>sample</code></pre></section>' +
    '<section data-moji-version="true"><h1>主题</h1><p>写给' +
    '<span data-moji-variable="12345678901234567890123456789012" data-name="受众" data-moji-field="true">读者</span></p></section>', true)
  await expect(page.locator('.tiptap')).toHaveCount(2)
  const before = await snapshot(page)
  const toolbar = page.getByRole('button', { name: '标题', exact: true })
  const buttonSize = await toolbar.boundingBox()
  for (const size of [24, 11, 28]) {
    if (size !== 24) await page.evaluate(fontSize => (window as any).MojiEditor.configure({ fontSize }), size)
    const sizes = await page.locator('.tiptap p, .tiptap pre, .moji-variable-content')
      .evaluateAll(nodes => nodes.map(node => getComputedStyle(node).fontSize))
    expect(new Set(sizes)).toEqual(new Set([size + 'px']))
    await expect(page.locator('.moji-variable-content')).toHaveCSS('font-size', size + 'px')
    await expect(page.locator('.tiptap h1')).toHaveCSS('font-size', size * 1.5 + 'px')
    for (const selector of ['p code', 'pre code']) {
      await expect(page.locator('.tiptap ' + selector)).toHaveCSS('font-size', size * 0.875 + 'px')
    }
    expect(await toolbar.boundingBox()).toEqual(buttonSize)
  }
  expect(await snapshot(page)).toEqual(before)
})

test('the heading menu restores normal text, alignment, selection and inline marks', async ({ page }) => {
  await load(page, '<p style="text-align: center">保留<strong>强调</strong></p><p>不变</p>')
  const body = page.locator('.tiptap')
  const before = await snapshot(page)
  const range = { from: 2, to: 4 }
  await page.evaluate(range => (window as any).MojiEditor.editor.chain().focus().setTextSelection(range).run(), range)
  await choose(page, '标题 1')
  await expect(body.locator('h1')).toHaveCSS('font-size', '36px')
  await choose(page, '标题 2')
  await expect(body.locator('h2')).toHaveCSS('font-size', '30px')
  const toolbar = page.getByRole('toolbar')
  const bounds = await toolbar.boundingBox()
  await page.getByRole('button', { name: '标题', exact: true }).click()
  const current = page.getByRole('menuitem', { name: '标题 2', exact: true })
  await expect(current).toHaveAttribute('aria-pressed', 'true')
  await expect(page.getByRole('menuitem', { name: '正文', exact: true })).toBeInViewport({ ratio: 1 })
  await page.getByRole('menuitem', { name: '正文', exact: true }).click()
  await expect(page.getByRole('menu')).toBeHidden()
  expect(await toolbar.boundingBox()).toEqual(bounds)
  await expect(body.locator('p').first()).toHaveCSS('font-size', '24px')
  await expect(body).toBeFocused()
  expect(await snapshot(page)).toEqual(before)
  expect(await page.evaluate(() => (window as any).MojiEditor.editor.state.selection.toJSON()))
    .toMatchObject({ anchor: range.from, head: range.to })
  await page.keyboard.press('Control+z')
  await expect(body.locator('h2 strong')).toHaveText('强调')
  await choose(page, '标题 2')
  expect(await snapshot(page)).toEqual(before)
})

test('a heading change covers the selection and can be reversed without extra blank lines', async ({ page }) => {
  await load(page, '<p>第一段</p><p style="text-align: right">第二段</p>')
  const body = page.locator('.tiptap')
  const before = await snapshot(page)
  await body.press('Control+a')
  await choose(page, '标题 1')
  await expect(body.locator('h1')).toHaveCount(2)
  await choose(page, '标题 1')
  expect(await snapshot(page)).toEqual(before)
  await page.keyboard.press('Control+Alt+2')
  await expect(body.locator('h2')).toHaveCount(2)
  await page.keyboard.press('Control+Alt+0')
  expect(await snapshot(page)).toEqual(before)

  await load(page, '<h1>开头</h1><blockquote><h2>引文</h2></blockquote><ul><li><p>保留列表</p></li></ul><p>末段</p>')
  await body.press('Control+a')
  await choose(page, '正文')
  await expect(body.locator('h1, h2')).toHaveCount(0)
  await expect(body.locator('blockquote > p')).toHaveText('引文')
  await expect(body.locator('li > p')).toHaveText('保留列表')
})
