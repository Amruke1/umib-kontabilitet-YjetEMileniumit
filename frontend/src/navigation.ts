export const pageTitles = {
  overview: 'Përmbledhja', customers: 'Klientët', products: 'Artikujt', suppliers: 'Furnitorët',
  purchases: 'Blerjet', orders: 'Faturat / porositë', stock: 'Magazina', payments: 'Pagesat',
  accounting: 'Kontabiliteti', journals: 'Ditari', reports: 'Raportet', business: 'Biznesi',
  users: 'Stafi', profile: 'Profili im',
}
export type Page = keyof typeof pageTitles
export type NavigationItem = { page: Page; visible: boolean }
