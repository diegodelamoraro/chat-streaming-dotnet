import { useSyncExternalStore } from 'react'
import { session } from './api/client'
import { AuthScreen } from './auth/AuthScreen'
import { ChatLayout } from './chat/ChatLayout'
import './App.css'

export default function App() {
  // Si la renovación del token falla, el cliente HTTP cierra la sesión y esto vuelve a la pantalla de acceso.
  const signedIn = useSyncExternalStore(session.subscribe, session.isSignedIn)
  return signedIn ? <ChatLayout /> : <AuthScreen />
}
