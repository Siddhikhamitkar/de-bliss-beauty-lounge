// Production host for the De Bliss admin web app on Azure App Service (Node).
//
// Serves the built single-page app from ./dist and forwards every /api/*
// request to the DeBliss API. Forwarding keeps the browser's API calls on the
// admin site's own address, exactly like the Vite dev proxy does locally, so
// the app's relative `/api` calls and the API's HttpOnly, SameSite=Strict
// session cookie work unchanged.
//
// No dependencies: Node's built-in http/https/fs only.
//
// Settings (App Service → Environment variables):
//   API_BASE_URL  https address of the API, e.g. https://app-debliss-api-prod-....azurewebsites.net (required)
//   PORT          set by App Service

import { createReadStream, statSync } from 'node:fs'
import http from 'node:http'
import https from 'node:https'
import path from 'node:path'
import { fileURLToPath } from 'node:url'

const port = Number(process.env.PORT) || 8080
const distDir = path.join(path.dirname(fileURLToPath(import.meta.url)), 'dist')
const indexFile = path.join(distDir, 'index.html')

const apiBase = (() => {
  const raw = (process.env.API_BASE_URL || '').trim()
  try {
    const url = new URL(raw)
    if (url.protocol !== 'https:' && url.hostname !== 'localhost') throw new Error('must be https')
    return url
  } catch {
    console.error(`API_BASE_URL is missing or invalid ("${raw}"); /api requests will fail with 502.`)
    return null
  }
})()

const contentTypes = {
  '.html': 'text/html; charset=utf-8',
  '.js': 'text/javascript; charset=utf-8',
  '.mjs': 'text/javascript; charset=utf-8',
  '.css': 'text/css; charset=utf-8',
  '.json': 'application/json; charset=utf-8',
  '.svg': 'image/svg+xml',
  '.png': 'image/png',
  '.jpg': 'image/jpeg',
  '.jpeg': 'image/jpeg',
  '.gif': 'image/gif',
  '.webp': 'image/webp',
  '.ico': 'image/x-icon',
  '.woff': 'font/woff',
  '.woff2': 'font/woff2',
  '.ttf': 'font/ttf',
  '.txt': 'text/plain; charset=utf-8',
  '.map': 'application/json; charset=utf-8',
}

const securityHeaders = {
  'X-Content-Type-Options': 'nosniff',
  'X-Frame-Options': 'DENY',
  'Referrer-Policy': 'strict-origin-when-cross-origin',
  'Strict-Transport-Security': 'max-age=31536000',
}

// Hop-by-hop headers are connection-specific and must not be forwarded.
const hopByHop = new Set([
  'connection', 'keep-alive', 'proxy-authenticate', 'proxy-authorization',
  'te', 'trailer', 'transfer-encoding', 'upgrade', 'host',
])

function proxyToApi(req, res) {
  if (!apiBase) {
    res.writeHead(502, { 'Content-Type': 'text/plain; charset=utf-8' })
    res.end('The API address is not configured.')
    return
  }

  const headers = {}
  for (const [name, value] of Object.entries(req.headers)) {
    if (!hopByHop.has(name.toLowerCase())) headers[name] = value
  }
  const clientIp = (req.headers['x-forwarded-for'] || req.socket.remoteAddress || '').toString()
  headers['x-forwarded-for'] = clientIp
  headers['x-forwarded-proto'] = 'https'
  headers['x-forwarded-host'] = req.headers.host || ''

  const target = new URL(req.url, apiBase)
  const transport = target.protocol === 'https:' ? https : http
  const upstream = transport.request(
    target,
    { method: req.method, headers, timeout: 120_000 },
    apiRes => {
      const outHeaders = {}
      for (const [name, value] of Object.entries(apiRes.headers)) {
        if (!hopByHop.has(name.toLowerCase())) outHeaders[name] = value
      }
      res.writeHead(apiRes.statusCode || 502, outHeaders)
      apiRes.pipe(res)
    },
  )

  upstream.on('timeout', () => upstream.destroy(new Error('API request timed out')))
  upstream.on('error', error => {
    console.error(`API proxy error for ${req.method} ${req.url}: ${error.message}`)
    if (!res.headersSent) {
      res.writeHead(502, { 'Content-Type': 'text/plain; charset=utf-8' })
      res.end('The salon system is not reachable right now. Please try again in a moment.')
    } else {
      res.destroy()
    }
  })
  req.pipe(upstream)
}

function sendFile(res, filePath, isIndex) {
  const ext = path.extname(filePath).toLowerCase()
  const cache = isIndex
    ? 'no-cache'
    : filePath.startsWith(path.join(distDir, 'assets') + path.sep)
      ? 'public, max-age=31536000, immutable' // Vite fingerprints these file names.
      : 'public, max-age=3600'
  res.writeHead(200, {
    ...securityHeaders,
    'Content-Type': contentTypes[ext] || 'application/octet-stream',
    'Cache-Control': cache,
  })
  createReadStream(filePath).pipe(res)
}

function serveApp(req, res) {
  if (req.method !== 'GET' && req.method !== 'HEAD') {
    res.writeHead(405, { Allow: 'GET, HEAD' })
    res.end()
    return
  }

  let pathname
  try {
    pathname = decodeURIComponent(new URL(req.url, 'http://local').pathname)
  } catch {
    res.writeHead(400)
    res.end()
    return
  }

  const filePath = path.normalize(path.join(distDir, pathname))
  if (filePath.startsWith(distDir + path.sep)) {
    try {
      if (statSync(filePath).isFile()) return sendFile(res, filePath, filePath === indexFile)
    } catch {
      // Not a file: fall through.
    }
  }

  // A missing asset is a real 404; any other path is a client-side route.
  if (pathname.startsWith('/assets/') || path.extname(pathname) !== '') {
    res.writeHead(404, { 'Content-Type': 'text/plain; charset=utf-8' })
    res.end('Not found')
    return
  }
  sendFile(res, indexFile, true)
}

const server = http.createServer((req, res) => {
  if (req.url === '/healthz') {
    res.writeHead(200, { 'Content-Type': 'text/plain; charset=utf-8', 'Cache-Control': 'no-store' })
    res.end('ok')
    return
  }
  if (req.url === '/api' || req.url.startsWith('/api/')) return proxyToApi(req, res)
  serveApp(req, res)
})

server.listen(port, () => {
  console.log(`De Bliss admin listening on ${port}; API: ${apiBase ? apiBase.origin : 'NOT CONFIGURED'}`)
})
