import 'highlight.js/styles/github.css'
import ReactMarkdown, { type Components } from 'react-markdown'
import rehypeHighlight from 'rehype-highlight'
import rehypeSanitize from 'rehype-sanitize'

/**
 * Respuestas del modelo como Markdown (design.md, decisión 11). react-markdown no interpreta HTML crudo
 * (lo muestra como texto) y elimina URLs "javascript:"; rehype-sanitize sanea además el árbol resultante.
 * El resaltado va después del saneado: solo añade marcado propio sobre el código ya saneado.
 */
const components: Components = {
  a: ({ node: _node, ...props }) => <a {...props} target="_blank" rel="noopener noreferrer" />,
}

export function Markdown({ text }: { text: string }) {
  return (
    <div className="markdown">
      <ReactMarkdown rehypePlugins={[rehypeSanitize, [rehypeHighlight, { detect: true }]]} components={components}>
        {text}
      </ReactMarkdown>
    </div>
  )
}
