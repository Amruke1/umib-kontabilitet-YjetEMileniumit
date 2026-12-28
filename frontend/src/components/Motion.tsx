import { useEffect, useRef } from 'react'
import { useReducedMotion } from './useReducedMotion'

export function AnimatedCounter({ value, currency = false }: { value: number; currency?: boolean }) {
  const element = useRef<HTMLSpanElement>(null)
  const previous = useRef(0)
  const reduced = useReducedMotion()
  const format = (amount: number) => new Intl.NumberFormat('sq-XK', currency
    ? { style: 'currency', currency: 'EUR', maximumFractionDigits: 2 }
    : { maximumFractionDigits: 0 }).format(amount)
  const label = format(value)
  useEffect(() => {
    const start = performance.now(), from = previous.current
    let frame = 0
    const render = (now: number) => {
      const progress = reduced ? 1 : Math.min((now - start) / 900, 1)
      const amount = from + (value - from) * (1 - (1 - progress) ** 3)
      previous.current = amount
      if (element.current) element.current.textContent = new Intl.NumberFormat('sq-XK', currency
        ? { style: 'currency', currency: 'EUR', maximumFractionDigits: 2 }
        : { maximumFractionDigits: 0 }).format(amount)
      if (progress < 1) frame = requestAnimationFrame(render)
    }
    frame = requestAnimationFrame(render)
    return () => cancelAnimationFrame(frame)
  }, [value, currency, reduced])
  return <><span aria-hidden="true" ref={element}>{label}</span><span className="visually-hidden">{label}</span></>
}

export function CurvedIndicator({ position, horizontal = false }: { position: number; horizontal?: boolean }) {
  const ref = useRef<HTMLDivElement>(null)
  const current = useRef(position), velocity = useRef(0)
  const reduced = useReducedMotion()
  useEffect(() => {
    let frame = 0, last = performance.now()
    const render = (now: number) => {
      const dt = Math.min((now - last) / 1000, .025)
      last = now
      if (reduced) { current.current = position; velocity.current = 0 }
      else {
        velocity.current += ((position - current.current) * 350 - velocity.current * 30) / .8 * dt
        current.current += velocity.current * dt
      }
      if (ref.current) ref.current.style.transform = horizontal ? `translateX(${current.current}px)` : `translateY(${current.current}px)`
      if (!reduced && (Math.abs(position - current.current) > .1 || Math.abs(velocity.current) > .1)) frame = requestAnimationFrame(render)
    }
    frame = requestAnimationFrame(render)
    return () => cancelAnimationFrame(frame)
  }, [position, horizontal, reduced])
  return <div ref={ref} className={`curved-indicator ${horizontal ? 'horizontal' : ''}`} aria-hidden="true" />
}
