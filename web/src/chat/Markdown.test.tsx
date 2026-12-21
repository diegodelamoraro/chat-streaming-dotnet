import { cleanup, render } from '@testing-library/react'
import { afterEach, describe, expect, it } from 'vitest'
import { Markdown } from './Markdown'

// Tarea 9.6 — Markdown saneado: el contenido del modelo no puede ejecutar código en el navegador.

declare global {
  interface Window {
    __xss?: boolean
  }
}

afterEach(() => {
  cleanup()
  delete window.__xss
})

describe('Markdown', () => {
  it('un <script> en la respuesta no se ejecuta ni se inserta como elemento', () => {
    const { container } = render(<Markdown text={'Hola <script>window.__xss = true</script> mundo'} />)

    expect(container.querySelector('script')).toBeNull()
    expect(window.__xss).toBeUndefined()
  })

  it('un bloque de HTML con script tampoco se ejecuta', () => {
    const { container } = render(<Markdown text={'<div>\n<script>window.__xss = true</script>\n</div>'} />)

    expect(container.querySelector('script')).toBeNull()
    expect(window.__xss).toBeUndefined()
  })

  it('no crea manejadores de eventos ni imágenes desde HTML crudo', () => {
    const { container } = render(<Markdown text={'<img src="x" onerror="window.__xss = true">'} />)

    expect(container.querySelector('img')).toBeNull()
    expect(container.innerHTML).not.toMatch(/onerror=/i)
  })

  it('elimina los enlaces javascript:', () => {
    const { container } = render(<Markdown text={'[pulsa aquí](javascript:window.__xss=true)'} />)

    const href = container.querySelector('a')?.getAttribute('href') ?? ''
    expect(href.toLowerCase()).not.toContain('javascript:')
  })

  it('renderiza Markdown normal y abre los enlaces en otra pestaña de forma segura', () => {
    const { container } = render(<Markdown text={'**negrita** y [docs](https://learn.microsoft.com)'} />)

    expect(container.querySelector('strong')?.textContent).toBe('negrita')
    const link = container.querySelector('a')!
    expect(link.getAttribute('href')).toBe('https://learn.microsoft.com')
    expect(link.getAttribute('target')).toBe('_blank')
    expect(link.getAttribute('rel')).toBe('noopener noreferrer')
  })

  it('resalta los bloques de código', () => {
    const { container } = render(<Markdown text={'```csharp\nvar x = 1;\n```'} />)

    const code = container.querySelector('pre code')!
    expect(code.className).toContain('hljs')
    expect(code.querySelector('[class^="hljs-"]')).not.toBeNull()
  })
})
