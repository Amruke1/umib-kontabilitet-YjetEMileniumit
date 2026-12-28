const paths: Record<string, string> = {
  menu: 'M4 6h16 M4 12h16 M4 18h16',
  plus: 'M12 5v14 M5 12h14',
  close: 'm6 6 12 12 M6 18 18 6',
  back: 'M19 12H5 M11 6l-6 6 6 6',
  eye: 'M2 12s4-7 10-7 10 7 10 7-4 7-10 7S2 12 2 12 M15 12a3 3 0 1 1-6 0 3 3 0 0 1 6 0',
  calendar: 'M4 5h16v16H4z M8 3v4 M16 3v4 M4 10h16 M8 14h2 M14 14h2 M8 18h2',
  trending: 'm3 17 6-6 4 4 8-10 M15 5h6v6',
  journals: 'M4 3h14v18H4z M8 7h6 M8 11h6 M8 15h6 M18 5h2v16',
  reports: 'M4 3h12l4 4v14H4z M15 3v5h5 M8 16v-3 M12 16v-5 M16 16v-2', 
  overview: 'M3 3h7v7H3z M14 3h7v7h-7z M3 14h7v7H3z M14 14h7v7h-7z',
  customers: 'M16 21v-2a4 4 0 0 0-4-4H6a4 4 0 0 0-4 4v2 M16 3a4 4 0 0 1 0 8 M22 21v-2a4 4 0 0 0-3-3.87 M13 7a4 4 0 1 1-8 0 4 4 0 0 1 8 0',
  products: 'M12 3 3 7.5v9L12 21l9-4.5v-9L12 3z M3 7.5l9 4.5 9-4.5 M12 12v9 M7.5 5.25l9 4.5',
  suppliers: 'M1 4h14v13H1z M15 9h4l3 4v4h-7 M8 19a2 2 0 1 1-4 0 2 2 0 0 1 4 0 M20 19a2 2 0 1 1-4 0 2 2 0 0 1 4 0',
  purchases: 'M5 7h14l2 14H3L5 7z M8 8V6a4 4 0 0 1 8 0v2',
  orders: 'M6 3h12v18l-3-2-3 2-3-2-3 2V3z M9 7h6 M9 11h6 M9 15h3',
  stock: 'M3 21V8l9-5 9 5v13 M1 21h22 M7 21V11h10v10 M7 15h10 M7 18h10',
  payments: 'M3 5h17v15H3z M3 8V4h14 M15 11h7v6h-7z M18 14h1',
  accounting: 'M3 3v18h18 M7 16v-5 M12 16V7 M17 16V4',
  business: 'M4 21V3h12v18 M16 9h4v12 M8 7h4 M8 11h4 M8 15h4 M8 21v-2h4v2 M2 21h20',
  users: 'M16 21v-2a4 4 0 0 0-4-4H6a4 4 0 0 0-4 4v2 M13 7a4 4 0 1 1-8 0 4 4 0 0 1 8 0 M19 7v6 M16 10h6',
  profile: 'M20 21v-2a7 7 0 0 0-14 0v2 M17 7a4 4 0 1 1-8 0 4 4 0 0 1 8 0',
  logout: 'M9 21H4V3h5 M9 12h13 M17 7l5 5-5 5',
  arrow: 'M5 12h14 M13 6l6 6-6 6',
  mail: 'M3 5h18v14H3z M3 5l9 8 9-8',
  phone: 'M5 3h4l2 5-3 2a15 15 0 0 0 6 6l2-3 5 2v4a2 2 0 0 1-2 2C10 21 3 14 3 5a2 2 0 0 1 2-2z',
  chevron: 'm8 10 4 4 4-4',
}

export default function Icon({ name, className }: { name: string; className?: string }) {
  return <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.65" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true" className={className}><path d={paths[name] ?? paths.overview} /></svg>
}
