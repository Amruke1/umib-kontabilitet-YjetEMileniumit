import type { ComponentPropsWithoutRef } from 'react'

type Props = ComponentPropsWithoutRef<'input'> & { type: 'tel' | 'number' | 'digits' }

export function NumericInput({ type, onChange, ...props }: Props) {
  const decimal = type === 'number' && props.step !== '1'
  const phone = type === 'tel'
  const valid = (value: string) => phone ? /^\+?[0-9 ()-]*$/.test(value)
    : decimal ? /^\d*\.?\d*$/.test(value) : /^\d*$/.test(value)

  return <input
    {...props}
    type={type === 'digits' ? 'text' : type}
    inputMode={phone ? 'tel' : decimal ? 'decimal' : 'numeric'}
    onKeyDown={event => {
      if (event.ctrlKey || event.metaKey || event.altKey || event.key.length !== 1) return
      if (!valid(event.key) && !(decimal && event.key === ',')) event.preventDefault()
    }}
    onBeforeInput={event => {
      if (!valid(event.data) && !(decimal && event.data === ',')) event.preventDefault()
    }}
    onPaste={event => {
      if (!valid(event.clipboardData.getData('text'))) event.preventDefault()
    }}
    onDrop={event => {
      if (!valid(event.dataTransfer.getData('text'))) event.preventDefault()
    }}
    onChange={event => {
      if (valid(event.currentTarget.value)) onChange?.(event)
    }}
  />
}
