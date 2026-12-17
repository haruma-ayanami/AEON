import Fuse from 'fuse.js'

export function searchPages<T extends { name: string; to: string }>(pages: T[], query: string): T[] {
  const normalize = (value: string) => value.toLocaleLowerCase().replaceAll('ё', 'е')
  const text = normalize(query.trim())
  if (!text) return pages
  const entries = pages.map(page => ({ page, name: normalize(page.name), path: page.to }))
  const search = new Fuse(entries, {
    keys: [{ name: 'name', weight: 0.85 }, { name: 'path', weight: 0.15 }],
    threshold: 0.32, ignoreLocation: true,
  })
  return search.search(text).map(result => result.item.page)
}
