// Isolated development SMTP sink. Never sends mail to another server.
import net from 'node:net'
import { mkdir, writeFile } from 'node:fs/promises'
import path from 'node:path'
import { randomUUID } from 'node:crypto'

const directory = path.resolve(process.argv[2] || '.local/smtp')
await mkdir(directory, { recursive: true })
const server = net.createServer(socket => {
  let buffer = '', message = [], inData = false, size = 0
  socket.setTimeout(30000, () => socket.destroy())
  socket.setEncoding('utf8')
  socket.write('220 localhost AEON capture\r\n')
  socket.on('data', async chunk => {
    buffer += chunk
    if (buffer.length > 1024 * 1024) return socket.destroy()
    while (buffer.includes('\n')) {
      const index = buffer.indexOf('\n')
      const line = buffer.slice(0, index).replace(/\r$/, '')
      buffer = buffer.slice(index + 1)
      if (inData) {
        if (line === '.') {
          inData = false
          try {
            await writeFile(path.join(directory, randomUUID()+'.eml'), message.join('\r\n'), {flag:'wx'})
            socket.write('250 Stored locally\r\n')
          } catch { socket.write('451 Local storage failure\r\n') }
          message = []
          size = 0
        } else {
          size += line.length
          if (size > 1024 * 1024) return socket.destroy()
          message.push(line.startsWith('..') ? line.slice(1) : line)
        }
      } else if (/^EHLO /i.test(line)) socket.write('250-localhost\r\n250 SIZE 1048576\r\n')
      else if (/^(HELO |MAIL FROM:|RCPT TO:|RSET|NOOP)/i.test(line)) socket.write('250 OK\r\n')
      else if (/^DATA$/i.test(line)) { inData = true; socket.write('354 End with dot\r\n') }
      else if (/^QUIT$/i.test(line)) { socket.end('221 Bye\r\n'); return }
      else socket.write('502 Unsupported\r\n')
    }
  })
  socket.on('error', () => {})
})
server.listen(2525, '127.0.0.1', () => process.stdout.write('Local SMTP sink listening on 127.0.0.1:2525\n'))
process.on('SIGINT', () => server.close())
