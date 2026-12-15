import Logo from '../Logo'
import '../landing.css'

const features = [
  ['online-shopping', 'Shitjet', 'Regjistro klientët dhe ndiq porositë deri te dorëzimi.'],
  ['warehouse', 'Magazina', 'Kontrollo sasitë në stok, rezervimet dhe lëvizjet e mallrave.'],
  ['wallet', 'Financat', 'Ndiq pagesat dhe kontrollo bilancin e biznesit.'],
]

export default function Landing({ enter, register }: { enter: (signup: boolean) => void; register: boolean }) {
  return <div className="landing">
    <header>
      <img className="erp-star" src="/star.svg" alt="Mini ERP" />
      <button onClick={() => enter(false)}>Hyr <span aria-hidden="true">↗</span></button>
    </header>
    <main>
      <section className="erp-hero">
        <svg aria-hidden="true" viewBox="0 0 1200 460" className="orbit">
          <ellipse cx="600" cy="230" rx="570" ry="168" transform="rotate(-9 600 230)" fill="none" stroke="#dfd3fc" strokeDasharray="5 7"/>
          {[[106,190,1],[230,358,.55],[960,64,.7],[1104,240,1.1],[826,410,.45],[398,40,.4]].map(([x,y,s]) =>
            <path key={x} transform={`translate(${x},${y}) scale(${s})`} fill={s > .8 ? '#a575f3' : '#6940c1'} d="M0-24Q2-2 22 0Q2 2 0 24Q-2 2-22 0Q-2-2 0-24"/> )}
        </svg>
        <Logo heading />
        <p>Shitjet, stoku dhe financat e biznesit tënd në një vend.</p>
        <div className="erp-actions">
          <button onClick={() => enter(false)}>Hyr në sistem <span aria-hidden="true">→</span></button>
          {register && <button onClick={() => enter(true)}>Krijo llogari</button>}
        </div>
      </section>
      <section className="erp-features" aria-label="Modulet kryesore">
        {features.map(([icon,title,description]) => <article key={title}>
          <span aria-hidden="true" style={{maskImage:`url(/icons/${icon}.webp)`}}/>
          <div><h2>{title}</h2><p>{description}</p></div>
        </article>)}
      </section>
    </main>
  </div>
}
