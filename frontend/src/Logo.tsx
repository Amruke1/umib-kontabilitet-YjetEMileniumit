export default function Logo({ heading = false }: { heading?: boolean }) {
  const Tag = heading ? 'h1' : 'div'
  return <Tag className="erp-logo"><img src="/star.svg" alt="" /><span>mini<b>ERP</b><small>YJET E MILENIUMIT</small><i>Edhe yjet i kemi në bilanc.</i></span></Tag>
}
