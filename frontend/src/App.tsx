import { useMemo, useState } from 'react'

type View = 'login' | 'register' | 'forgotRequest' | 'forgotVerify' | 'forgotReset'

const baseUrl = 'http://localhost:5216' // backend AuthController base URL

export default function App() {
	const [view, setView] = useState<View>('login')
	const [email, setEmail] = useState('')
	const [password, setPassword] = useState('')
	const [phoneNumber, setPhoneNumber] = useState('')
	const [location, setLocation] = useState('')
	const [token, setToken] = useState<string | null>(null)
	const [resetCode, setResetCode] = useState('')
	const [loading, setLoading] = useState(false)
	const [error, setError] = useState<string | null>(null)
	const [info, setInfo] = useState<string | null>(null)

	// Theme colors (Primary #5c0101 & darker shade)
	const burgundy = '#5c0101'
	const burgundyDark = '#3a0000'
	const panelStyle = useMemo(() => ({
		position: 'relative' as const,
		width: 380,
		maxWidth: '92vw',
		borderRadius: 20,
		background: '#ffffff',
		color: burgundy,
		padding: 28,
		boxShadow: '0 30px 60px rgba(0,0,0,0.25)',
		overflow: 'hidden',
	}), [])

	const switcherStyle = {
		display: 'grid',
		gridTemplateColumns: '1fr 1fr',
		gap: 8,
		background: 'rgba(122,31,43,0.08)',
		padding: 6,
		borderRadius: 12,
		marginBottom: 16,
	}

	const pillStyle = (active: boolean) => ({
		padding: '10px 12px',
		borderRadius: 10,
		textAlign: 'center' as const,
		cursor: 'pointer',
		userSelect: 'none' as const,
		background: active ? 'rgba(122,31,43,0.18)' : 'transparent',
		transition: 'background 300ms ease',
	})

	const inputStyle = {
		width: '100%',
		padding: '12px 14px',
		borderRadius: 10,
		border: `1px solid ${burgundy}22`,
		background: '#ffffff',
		color: burgundy,
		outline: 'none',
	}

	const buttonStyle = (variant: 'primary' | 'ghost' = 'primary') => ({
		width: '100%',
		padding: '12px 14px',
		borderRadius: 10,
		border: variant === 'ghost' ? `1px solid ${burgundy}33` : 'none',
		background: variant === 'ghost' ? 'transparent' : `linear-gradient(135deg, ${burgundy}, ${burgundyDark})`,
		color: '#ffffff',
		cursor: 'pointer',
		fontWeight: 600,
		letterSpacing: 0.3,
	})

	const floatingBg = {
		position: 'absolute' as const,
		top: -90,
		right: -70,
		width: 240,
		height: 240,
		filter: 'blur(60px)',
		background: 'radial-gradient(closest-side, rgba(122,31,43,0.35), transparent)',
		animation: 'float 8s ease-in-out infinite',
		pointerEvents: 'none' as const,
	}

	const floatingBg2 = {
		position: 'absolute' as const,
		bottom: -70,
		left: -60,
		width: 240,
		height: 240,
		filter: 'blur(60px)',
		background: 'radial-gradient(closest-side, rgba(255,255,255,0.5), transparent)',
		animation: 'float 9s ease-in-out infinite',
		animationDelay: '400ms',
		pointerEvents: 'none' as const,
	}

	// Polished, full-screen background assets (static SVGs to avoid runtime issues)
	const starsSvg = encodeURIComponent("<svg xmlns='http://www.w3.org/2000/svg' width='200' height='200' viewBox='0 0 200 200'><rect width='200' height='200' fill='none'/><g fill='%23ffffff' opacity='0.15'><circle cx='10' cy='20' r='1'/><circle cx='60' cy='40' r='1'/><circle cx='120' cy='30' r='1'/><circle cx='180' cy='50' r='1'/><circle cx='30' cy='120' r='1'/><circle cx='90' cy='150' r='1'/><circle cx='160' cy='110' r='1'/><circle cx='130' cy='180' r='1'/></g></svg>")

	const cloudsSvg = encodeURIComponent("<svg xmlns='http://www.w3.org/2000/svg' width='1200' height='280' viewBox='0 0 1200 280'><defs><linearGradient id='g' x1='0' x2='0' y1='0' y2='1'><stop offset='0' stop-color='%23ffffff' stop-opacity='0.28'/><stop offset='1' stop-color='%23ffffff' stop-opacity='0.06'/></linearGradient></defs><g fill='url(#g)'><ellipse cx='120' cy='120' rx='160' ry='50'/><ellipse cx='360' cy='100' rx='200' ry='60'/><ellipse cx='700' cy='130' rx='220' ry='58'/><ellipse cx='980' cy='110' rx='180' ry='52'/></g></svg>")

	const skylineFarSvg = encodeURIComponent(`
		<svg xmlns='http://www.w3.org/2000/svg' width='1400' height='280' viewBox='0 0 1400 280'>
			<rect width='1400' height='280' fill='none'/>
			<g fill='${burgundyDark}'>
				<rect x='0' y='120' width='70' height='160'/>
				<path d='M120 280 h90 v-190 l-45 -10 l-45 10 z' />
				<rect x='230' y='130' width='65' height='150'/>
				<path d='M310 280 h100 v-210 h-30 v-20 h-40 v20 h-30 z' />
				<rect x='430' y='140' width='80' height='140'/>
				<path d='M530 280 h110 v-230 h-30 l-25 -20 l-25 20 h-30 z' />
				<rect x='660' y='150' width='70' height='130'/>
				<rect x='740' y='120' width='90' height='160' rx='6'/>
				<rect x='850' y='160' width='65' height='120'/>
				<path d='M930 280 h95 v-185 h-25 l-20 -15 l-20 15 h-30 z' />
				<rect x='1040' y='150' width='70' height='130'/>
				<rect x='1125' y='125' width='85' height='155' rx='4'/>
				<rect x='1220' y='170' width='75' height='110'/>
			</g>
		</svg>
	`)


	const skylineMidSvg = encodeURIComponent(`
		<svg xmlns='http://www.w3.org/2000/svg' width='1400' height='360' viewBox='0 0 1400 360'>
			<rect width='1400' height='360' fill='none'/>
			<g fill='${burgundy}'>
				<path d='M0 360 h110 v-180 h-40 v-20 h-30 v20 h-40 z'/>
				<rect x='120' y='140' width='130' height='220' rx='4'/>
				<path d='M270 360 h100 v-160 l-50 -20 -50 20 z'/>
				<rect x='380' y='120' width='150' height='240' rx='6'/>
				<rect x='540' y='170' width='105' height='190'/>
				<path d='M660 360 h170 v-260 h-40 l-45 -30 -45 30 h-40 z' />
				<rect x='850' y='160' width='110' height='200'/>
				<path d='M970 360 h150 v-230 h-30 v-20 h-90 v20 h-30 z'/>
				<rect x='1140' y='190' width='100' height='170'/>
				<rect x='1250' y='140' width='150' height='220' rx='6'/>
			</g>
			<g fill='#ffffff' opacity='0.25'>
				<rect x='24' y='220' width='5' height='12'/>
				<rect x='64' y='240' width='5' height='10'/>
				<rect x='148' y='230' width='5' height='12'/>
				<rect x='212' y='250' width='5' height='10'/>
				<rect x='396' y='230' width='5' height='12'/>
				<rect x='468' y='260' width='5' height='10'/>
			</g>
			<g stroke='#ffffff' stroke-opacity='0.35' stroke-width='2' fill='none'>
				<path d='M360 190 q35 -25 70 0 t70 0' />
			</g>
		</svg>
	`)


	const skylineNearSvg = encodeURIComponent(`
		<svg xmlns='http://www.w3.org/2000/svg' width='1600' height='460' viewBox='0 0 1600 460'>
			<rect width='1600' height='460' fill='none'/>
			<g fill='${burgundy}'>
				<path d='M0 460 h130 v-240 h-40 v-30 h-50 v30 h-40 z'/>
				<rect x='140' y='190' width='170' height='270' rx='6'/>
				<path d='M330 460 h120 v-200 l-60 -35 -60 35 z'/>
				<path d='M470 460 h190 v-330 h-50 l-45 -40 -45 40 h-50 z'/>
				<rect x='680' y='230' width='140' height='230'/>
				<path d='M840 460 h210 v-360 h-50 v-20 h-110 v20 h-50 z'/>
				<rect x='1060' y='210' width='150' height='250' rx='6'/>
				<path d='M1230 460 h140 v-220 l-70 -30 -70 30 z'/>
				<path d='M1390 460 h180 v-300 h-40 l-30 -25 -30 25 h-80 z'/>
			</g>
			<!-- Eiffel-like tower -->
			<g transform='translate(300,170)' fill='${burgundy}'>
				<polygon points='60,0 80,0 120,240 20,240'/>
				<rect x='0' y='240' width='140' height='12'/>
				<rect x='-4' y='190' width='148' height='6'/>
			</g>
			<!-- London Eye style wheel -->
			<g transform='translate(930,260)' stroke='#ffffff' stroke-opacity='0.4'>
				<circle cx='0' cy='80' r='70' fill='none' stroke-width='2'/>
				<g fill='#ffffff' fill-opacity='0.45'>
					<circle cx='0' cy='150' r='4'/>
					<circle cx='60.6' cy='135.3' r='4'/>
					<circle cx='99.0' cy='92.8' r='4'/>
					<circle cx='99.0' cy='67.2' r='4'/>
					<circle cx='60.6' cy='24.7' r='4'/>
					<circle cx='0' cy='10' r='4'/>
					<circle cx='-60.6' cy='24.7' r='4'/>
					<circle cx='-99.0' cy='67.2' r='4'/>
					<circle cx='-99.0' cy='92.8' r='4'/>
					<circle cx='-60.6' cy='135.3' r='4'/>
				</g>
			</g>
			<!-- Gondola cable with cars -->
			<g stroke='#ffffff' stroke-opacity='0.45'>
				<path d='M40 210 Q 400 100 760 210 T 1500 210' fill='none'/>
				<g><line x1='200' y1='210' x2='200' y2='245' /><rect x='186' y='245' width='28' height='18' fill='#ffffff' fill-opacity='0.35' rx='3'/></g>
				<g><line x1='520' y1='210' x2='520' y2='245' /><rect x='506' y='245' width='28' height='18' fill='#ffffff' fill-opacity='0.35' rx='3'/></g>
				<g><line x1='840' y1='210' x2='840' y2='245' /><rect x='826' y='245' width='28' height='18' fill='#ffffff' fill-opacity='0.35' rx='3'/></g>
				<g><line x1='1160' y1='210' x2='1160' y2='245' /><rect x='1146' y='245' width='28' height='18' fill='#ffffff' fill-opacity='0.35' rx='3'/></g>
				<g><line x1='1440' y1='210' x2='1440' y2='245' /><rect x='1426' y='245' width='28' height='18' fill='#ffffff' fill-opacity='0.35' rx='3'/></g>
			</g>
		</svg>
	`)

	const skyWrap = {
		position: 'fixed' as const,
		inset: 0,
		zIndex: 0 as const,
		pointerEvents: 'none' as const,
		background: `radial-gradient(1600px 1000px at 10% 10%, ${burgundy} 10%, ${burgundyDark}), linear-gradient(180deg, ${burgundyDark}, #1b0000)`
	}

	const layerBase = {
		position: 'absolute' as const,
		left: 0,
		right: 0,
		bottom: 0,
		backgroundRepeat: 'repeat-x' as const,
		backgroundPosition: '0 100%' as const,
	}

	const layerFar = {
		...layerBase,
		height: '100vh',
		backgroundSize: '1400px 45vh',
		backgroundImage: `url("data:image/svg+xml,${skylineFarSvg}")`,
		opacity: 0.35,
		animation: 'moveFar 90s linear infinite',
	}

	const layerMid = {
		...layerBase,
		height: '100vh',
		backgroundSize: '1400px 60vh',
		backgroundImage: `url("data:image/svg+xml,${skylineMidSvg}")`,
		opacity: 0.55,
		animation: 'moveMid 60s linear infinite',
	}

	const layerNear = {
		...layerBase,
		height: '100vh',
		backgroundSize: '1600px 75vh',
		backgroundImage: `url("data:image/svg+xml,${skylineNearSvg}")`,
		opacity: 0.85,
		animation: 'moveNear 40s linear infinite',
	}

	// Ground gradient to anchor silhouettes visually
	const groundOverlay = {
		position: 'fixed' as const,
		left: 0,
		right: 0,
		bottom: 0,
		height: '16vh',
		background: `linear-gradient(0deg, #00000055, transparent)`,
		pointerEvents: 'none' as const,
		zIndex: 1 as const,
	}

	// 4) Stars and clouds layers (top of sky)
	const layerStars = {
		position: 'fixed' as const,
		inset: 0,
		backgroundImage: `url("data:image/svg+xml,${starsSvg}")`,
		backgroundSize: '200px 200px',
		backgroundRepeat: 'repeat',
		opacity: 0.25,
		animation: 'moveStars 120s linear infinite',
		pointerEvents: 'none' as const,
		zIndex: 0 as const,
	}

	const layerClouds = {
		position: 'fixed' as const,
		left: 0,
		right: 0,
		top: 0,
		height: '40vh',
		backgroundImage: `url("data:image/svg+xml,${cloudsSvg}")`,
		backgroundSize: '800px 240px',
		backgroundRepeat: 'repeat-x',
		opacity: 0.35,
		animation: 'moveClouds 80s linear infinite',
		pointerEvents: 'none' as const,
		zIndex: 0 as const,
	}

	const submit = async () => {
		if (view !== 'login' && view !== 'register') return
		setError(null)
		setInfo(null)
		setLoading(true)
		try {
			const path = view === 'login' ? 'login' : 'register'
			const payload: any = { email, password }
			if (view === 'register') {
				payload.phoneNumber = phoneNumber || null
				payload.location = location || null
			}
			const res = await fetch(`${baseUrl}/api/auth/${path}`, {
				method: 'POST',
				headers: { 'Content-Type': 'application/json' },
				body: JSON.stringify(payload),
			})
			if (!res.ok) {
				const txt = await res.text()
				throw new Error(txt || 'İşlem başarısız')
			}
			if (view === 'login') {
				const data = await res.json()
				setToken(data.token)
			} else {
				setView('login')
			}
		} catch (e: any) {
			setError(e.message)
		} finally {
			setLoading(false)
		}
	}

	const handleForgotRequest = async () => {
		setError(null)
		setInfo(null)
		setLoading(true)
		try {
			const res = await fetch(`${baseUrl}/api/auth/forgot-password`, {
				method: 'POST',
				headers: { 'Content-Type': 'application/json' },
				body: JSON.stringify({ email }),
			})
			if (!res.ok) {
				const txt = await res.text()
				throw new Error(txt || 'İşlem başarısız')
			}
			setInfo('Eğer mail kayıtlıysa doğrulama kodu gönderildi. Lütfen mail kutunu kontrol et.')
			setView('forgotVerify')
		} catch (e: any) {
			setError(e.message)
		} finally {
			setLoading(false)
		}
	}

	const handleVerifyCode = async () => {
		if (!resetCode.trim()) {
			setError('Doğrulama kodu gereklidir.')
			return
		}
		setError(null)
		setInfo(null)
		setLoading(true)
		try {
			const res = await fetch(`${baseUrl}/api/auth/forgot-password/verify`, {
				method: 'POST',
				headers: { 'Content-Type': 'application/json' },
				body: JSON.stringify({ email, code: resetCode }),
			})
			if (!res.ok) {
				let msg = 'Kod doğrulanamadı.'
				try {
					const data = await res.json()
					if (data?.message) msg = data.message
				} catch {
					const txt = await res.text()
					if (txt) msg = txt
				}
				throw new Error(msg)
			}
			setInfo('Kod doğrulandı. Yeni şifreni belirleyebilirsin.')
			setView('forgotReset')
		} catch (e: any) {
			setError(e.message)
		} finally {
			setLoading(false)
		}
	}

	const handleResetPassword = async () => {
		if (!password.trim()) {
			setError('Yeni şifre gereklidir.')
			return
		}
		setError(null)
		setInfo(null)
		setLoading(true)
		try {
			const res = await fetch(`${baseUrl}/api/auth/forgot-password/reset`, {
				method: 'POST',
				headers: { 'Content-Type': 'application/json' },
				body: JSON.stringify({ email, code: resetCode, newPassword: password }),
			})
			if (!res.ok) {
				let msg = 'Şifre güncellenemedi.'
				try {
					const data = await res.json()
					if (data?.message) msg = data.message
				} catch {
					const txt = await res.text()
					if (txt) msg = txt
				}
				throw new Error(msg)
			}
			setInfo('Şifre başarıyla güncellendi. Artık yeni şifrenle giriş yapabilirsin.')
			setView('login')
			setPassword('')
			setResetCode('')
		} catch (e: any) {
			setError(e.message)
		} finally {
			setLoading(false)
		}
	}

	return (
		<div style={{ minHeight: '100dvh', display: 'grid', placeItems: 'center', position: 'relative' }}>
			<style>
				{`
					*{box-sizing:border-box}
					html,body{height:100%}
					body{margin:0;}
					@keyframes float {0%{transform:translateY(0)}50%{transform:translateY(-10px)}100%{transform:translateY(0)}}
					@keyframes fadeSlide {0%{opacity:0; transform: translateY(6px)}100%{opacity:1; transform: translateY(0)}}
					@keyframes moveFar {0%{background-position:0 bottom}100%{background-position:2000px bottom}}
					@keyframes moveMid {0%{background-position:0 bottom}100%{background-position:1600px bottom}}
					@keyframes moveNear {0%{background-position:0 bottom}100%{background-position:1200px bottom}}
					@keyframes moveClouds {0%{background-position:0 0}100%{background-position:1600px 0}}
					@keyframes moveStars {0%{background-position:0 0}100%{background-position:800px 0}}
				`}
			</style>
			<div style={skyWrap} />
			<div style={layerStars} />
			<div style={layerClouds} />
			<div style={layerFar} />
			<div style={layerMid} />
			<div style={layerNear} />
			<div style={groundOverlay} />
			<div style={panelStyle}>
				<div style={floatingBg} />
				<div style={floatingBg2} />
				<h2
					style={{
						margin: 0,
						marginBottom: 14,
						letterSpacing: 0.5,
						color: burgundy,
						position: 'relative',
						zIndex: 2,
					}}
				>
					{view === 'login' && 'Giriş Yap'}
					{view === 'register' && 'Kayıt Ol'}
					{view === 'forgotRequest' && 'Şifremi Unuttum'}
					{view === 'forgotVerify' && 'Kod Doğrulama'}
					{view === 'forgotReset' && 'Yeni Şifre Belirle'}
				</h2>

				{(view === 'login' || view === 'register') && (
					<div style={{ ...switcherStyle, position: 'relative', zIndex: 2 }}>
						<div onClick={() => { setView('login'); setError(null); setInfo(null); }} style={pillStyle(view === 'login')}>Giriş</div>
						<div onClick={() => { setView('register'); setError(null); setInfo(null); }} style={pillStyle(view === 'register')}>Kayıt</div>
					</div>
				)}

				<div style={{ display: 'grid', gap: 12, transition: 'all 300ms ease', animation: 'fadeSlide 280ms ease', position: 'relative', zIndex: 2 }}>
					{(view === 'login' || view === 'register') && (
						<>
							<input style={inputStyle} placeholder="E-posta" value={email} onChange={e => setEmail(e.target.value)} />
							<input style={inputStyle} type="password" placeholder="Şifre" value={password} onChange={e => setPassword(e.target.value)} />

							{view === 'register' && (
								<div style={{ display: 'grid', gap: 12, animation: 'fadeSlide 280ms ease' }}>
									<input style={inputStyle} placeholder="Telefon (opsiyonel)" value={phoneNumber} onChange={e => setPhoneNumber(e.target.value)} />
									<input style={inputStyle} placeholder="Konum (opsiyonel)" value={location} onChange={e => setLocation(e.target.value)} />
								</div>
							)}

							<button style={buttonStyle()} onClick={submit} disabled={loading}>
								{loading ? 'Gönderiliyor...' : view === 'login' ? 'Giriş Yap' : 'Kayıt Ol'}
							</button>

							{view === 'login' && (
								<div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: 8 }}>
									<button
										style={{ ...buttonStyle('ghost'), width: 'auto', padding: 8, color: '#ffffff', background: burgundy, border: `1px solid ${burgundy}` }}
										onClick={() => {
											setView('forgotRequest')
											setError(null)
											setInfo(null)
											setPassword('')
										}}
									>
										Şifremi unuttum
									</button>
									<button
										style={{ ...buttonStyle('ghost'), width: 'auto', padding: 8 }}
										onClick={() => {
											setView('register')
											setError(null)
											setInfo(null)
										}}
									>
										Hesabın yok mu?
									</button>
								</div>
							)}
							{view === 'register' && (
								<div style={{ display: 'flex', justifyContent: 'flex-end' }}>
									<button
										style={{ ...buttonStyle('ghost'), width: 'auto', padding: 8, color: '#ffffff', background: burgundy, border: `1px solid ${burgundy}` }}
										onClick={() => {
											setView('login')
											setError(null)
											setInfo(null)
										}}
									>
										Zaten hesabım var
									</button>
								</div>
							)}
						</>
					)}

					{view === 'forgotRequest' && (
						<>
							<input style={inputStyle} placeholder="Kayıtlı e-posta adresin" value={email} onChange={e => setEmail(e.target.value)} />
							<button style={buttonStyle()} onClick={handleForgotRequest} disabled={loading || !email.trim()}>
								{loading ? 'Gönderiliyor...' : 'Doğrulama kodu gönder'}
							</button>
							<button
								style={{ ...buttonStyle('ghost'), width: 'auto', padding: 8 }}
								onClick={() => {
									setView('login')
									setError(null)
									setInfo(null)
								}}
							>
								Giriş ekranına dön
							</button>
						</>
					)}

					{view === 'forgotVerify' && (
						<>
							<input style={{ ...inputStyle, opacity: 0.7 }} placeholder="E-posta" value={email} readOnly />
							<input style={inputStyle} placeholder="E-postana gelen 6 haneli kod" value={resetCode} onChange={e => setResetCode(e.target.value)} />
							<button style={buttonStyle()} onClick={handleVerifyCode} disabled={loading || !resetCode.trim()}>
								{loading ? 'Doğrulanıyor...' : 'Kodu doğrula'}
							</button>
							<button
								style={{ ...buttonStyle('ghost'), width: 'auto', padding: 8 }}
								onClick={() => {
									setView('forgotRequest')
									setError(null)
									setInfo(null)
								}}
							>
								Kodu tekrar gönder
							</button>
						</>
					)}

					{view === 'forgotReset' && (
						<>
							<input style={{ ...inputStyle, opacity: 0.7 }} placeholder="E-posta" value={email} readOnly />
							<input style={{ ...inputStyle, opacity: 0.7 }} placeholder="Doğrulama kodu" value={resetCode} readOnly />
							<input style={inputStyle} type="password" placeholder="Yeni şifren" value={password} onChange={e => setPassword(e.target.value)} />
							<button style={buttonStyle()} onClick={handleResetPassword} disabled={loading || !password.trim()}>
								{loading ? 'Güncelleniyor...' : 'Şifreyi güncelle'}
							</button>
							<button
								style={{ ...buttonStyle('ghost'), width: 'auto', padding: 8 }}
								onClick={() => {
									setView('login')
									setError(null)
									setInfo(null)
									setPassword('')
									setResetCode('')
								}}
							>
								Giriş ekranına dön
							</button>
						</>
					)}

					{error && <div style={{ color: burgundy, background: '#fbe7ea', padding: 8, borderRadius: 8 }}>{error}</div>}
					{info && !error && (
						<div style={{ color: burgundy, background: '#e7fbf0', padding: 8, borderRadius: 8 }}>
							{info}
						</div>
					)}
					{token && (
						<div style={{ marginTop: 8, background: '#f6f6f6', padding: 8, borderRadius: 8, color: burgundy }}>
							Erişim anahtarı: <code style={{ wordBreak: 'break-all' }}>{token}</code>
						</div>
					)}
				</div>
			</div>
		</div>
	)
}


