import { BrowserRouter as Router, Routes, Route, Link } from 'react-router-dom';
import VideogamesPage from './pages/VideogamesPage';
import UserProfilePage from './pages/UserProfilePage';
import UserListsPage from './pages/UserListsPage';
import ListDetailPage from './pages/ListDetailPage';
import SteamLibraryPage from './pages/SteamLibraryPage';
import PlayStationLibraryPage from './pages/PlayStationLibraryPage';
import AdminLayout from './pages/admin/AdminLayout';
import AdminOverviewPage from './pages/admin/AdminOverviewPage';
import AdminUsersPage from './pages/admin/AdminUsersPage';
import AdminAuditPage from './pages/admin/AdminAuditPage';
import AdminListsPage from './pages/admin/AdminListsPage';
import ConfirmEmailPage from './pages/account/ConfirmEmailPage';
import ResetPasswordPage from './pages/account/ResetPasswordPage';
import Navbar from './components/navbar';
import HomeScreen from './components/HomeScreen';
import { AuthProvider } from './contexts/AuthContext';
import { ErrorProvider } from './contexts/ErrorContext';
import { TrackingProvider } from './contexts/TrackingContext';
import { GameDialogProvider } from './contexts/GameDialogContext';
import { ConfirmProvider } from './contexts/ConfirmContext';
import GlobalErrorDisplay from './components/GlobalErrorDisplay';
import SaveIndicator from './components/ui/SaveIndicator';

const NotFound = () => (
  <div className="mx-auto flex max-w-xl flex-col items-start gap-4 px-6 py-24">
    <h1 className="text-4xl">No save file here</h1>
    <p className="text-base-content/70">This page doesn't exist, or it has moved.</p>
    <Link to="/" className="btn btn-primary">Go to the home page</Link>
  </div>
);

function App() {
  return (
    <ErrorProvider>
      <AuthProvider>
        <TrackingProvider>
          <Router>
            <ConfirmProvider>
            <GameDialogProvider>
              <div className="flex min-h-dvh flex-col bg-base-200 text-base-content">
                <a
                  href="#main"
                  className="sr-only focus:not-sr-only focus:fixed focus:left-4 focus:top-3 focus:z-[100] focus:rounded-[var(--radius-field)] focus:bg-primary focus:px-4 focus:py-2 focus:text-primary-content"
                >
                  Skip to content
                </a>
                <Navbar />
                <main id="main" className="flex-1">
                  <Routes>
                    <Route path="/" element={<HomeScreen />} />
                    <Route path="/videogames" element={<VideogamesPage />} />
                    <Route path="/profile" element={<UserProfilePage />} />
                    <Route path="/lists" element={<UserListsPage />} />
                    <Route path="/lists/:id" element={<ListDetailPage />} />
                    <Route path="/steam" element={<SteamLibraryPage />} />
                    <Route path="/playstation" element={<PlayStationLibraryPage />} />
                    <Route path="/admin" element={<AdminLayout />}>
                      <Route index element={<AdminOverviewPage />} />
                      <Route path="users" element={<AdminUsersPage />} />
                      <Route path="lists" element={<AdminListsPage />} />
                      <Route path="audit" element={<AdminAuditPage />} />
                    </Route>
                    <Route path="/confirm-email" element={<ConfirmEmailPage />} />
                    <Route path="/reset-password" element={<ResetPasswordPage />} />
                    <Route path="*" element={<NotFound />} />
                  </Routes>
                </main>
                <footer className="mt-16 border-t border-base-300">
                  <div className="mx-auto flex max-w-[1320px] flex-wrap items-center justify-between gap-3 px-4 py-6 text-sm text-muted sm:px-6 lg:px-8">
                    <span>SavePoint keeps track of the games you play.</span>
                    <span>
                      Game data from{' '}
                      <a href="https://www.igdb.com" className="underline underline-offset-2 hover:text-base-content" target="_blank" rel="noreferrer">
                        IGDB
                      </a>
                    </span>
                  </div>
                </footer>
              </div>
              <GlobalErrorDisplay />
              <SaveIndicator />
            </GameDialogProvider>
            </ConfirmProvider>
          </Router>
        </TrackingProvider>
      </AuthProvider>
    </ErrorProvider>
  );
}

export default App;
