import {
  MutationCache,
  QueryCache,
  QueryClient,
  type DefaultOptions,
} from '@tanstack/react-query'

// How every request the app makes through TanStack Query behaves when it
// fails, decided here once for the whole app.
//
// Nothing is tried again on its own. Every failure shows its error state at
// once, and the state has a way to ask again: "Try again", or the control
// that sent the request. TanStack Query's default would try a failed read
// three more times, over about seven seconds, during which the screen shows
// it as still loading and anything waiting on it waits too. Reads still
// happen again on their own where TanStack Query already does so: when the
// window regains focus and when the browser comes back online.
//
// Every request is sent even while the browser reports itself offline
// (`networkMode: 'always'`), so it fails at once and shows its error, rather
// than waiting unseen for the connection to come back.
const APP_DEFAULTS: DefaultOptions = {
  queries: { retry: false, networkMode: 'always' },
  mutations: { retry: false, networkMode: 'always' },
}

// The app's query client, as the app and the component tests make it. Its
// failures are reported to the browser console: TanStack Query logs nothing
// by itself, and the screens show a message but not why. The errors this app
// throws name the call and the status only, never a request body, so no
// password is written there.
export function createQueryClient() {
  return new QueryClient({
    defaultOptions: APP_DEFAULTS,
    queryCache: new QueryCache({ onError: report }),
    mutationCache: new MutationCache({ onError: report }),
  })
}

function report(error: Error) {
  console.error(error)
}
