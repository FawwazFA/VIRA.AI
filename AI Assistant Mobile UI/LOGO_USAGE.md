# Vira Logo Usage Guide

## Logo Components

Logo Vira telah diintegrasikan ke dalam aplikasi dengan komponen yang dapat digunakan kembali:

### 1. ViraLogo Component
Komponen logo lengkap dengan orbital rings dan efek glow.

```tsx
import { ViraLogo } from '../components/ViraLogo';

// Basic usage
<ViraLogo size={48} />

// With animation
<ViraLogo size={96} animated />

// With custom className
<ViraLogo size={64} className="my-custom-class" />
```

**Props:**
- `size`: number (default: 48) - Ukuran logo dalam pixels
- `animated`: boolean (default: false) - Menambahkan animasi fade-in dan scale
- `className`: string - Custom CSS classes

### 2. ViraIcon Component
Versi simplified untuk ukuran kecil (icon).

```tsx
import { ViraIcon } from '../components/ViraLogo';

<ViraIcon size={24} />
```

**Props:**
- `size`: number (default: 24) - Ukuran icon dalam pixels
- `className`: string - Custom CSS classes

## Lokasi File

- **Komponen React**: `src/app/components/ViraLogo.tsx`
- **SVG Favicon**: `public/vira-icon.svg`
- **Logo Images**: Simpan di `public/assets/` untuk versi PNG/JPG

## Penggunaan di Aplikasi

### Splash Screen
Logo ditampilkan dengan animasi saat aplikasi pertama kali dibuka:
- File: `src/app/pages/SplashScreen.tsx`
- Route: `/splash`

### Onboarding Screen
Logo ditampilkan di step pertama onboarding:
- File: `src/app/pages/OnboardingScreen.tsx`
- Route: `/onboarding`

### Main Chat Header
Icon kecil ditampilkan di header chat:
- File: `src/app/pages/MainChat.tsx`
- Route: `/`

## Design Specifications

### Colors
- Primary Gradient: `#A78BFA` → `#8B5CF6` → `#60A5FA`
- Background: `#2D3250` → `#1A1F3A`
- Orbital Dots: `#B794F6`, `#A78BFA`, `#60A5FA`, `#34D399`

### Effects
- Glow filter dengan blur radius 8px
- Inner glow dengan opacity 30%
- Orbital rings dengan opacity 30%

### Sizes
- Splash Screen: 120px
- Onboarding: 96px
- Header Icon: 20px
- Default: 48px

## Browser Support

Logo menggunakan SVG dengan gradients dan filters yang didukung oleh semua browser modern:
- Chrome/Edge 88+
- Firefox 85+
- Safari 14+
- Mobile browsers (iOS Safari 14+, Chrome Android 88+)

## Accessibility

Logo SVG sudah include:
- Semantic markup
- Proper viewBox untuk scaling
- Color contrast yang memenuhi WCAG AA standards

## Export untuk Platform Lain

Untuk export logo ke format lain:

1. **PNG/JPG**: Screenshot dari browser atau gunakan tool seperti Figma/Inkscape
2. **Android**: Simpan di `VIRA.Mobile/Resources/drawable/`
3. **iOS**: Simpan di asset catalog dengan multiple resolutions (@1x, @2x, @3x)

## Maintenance

Jika perlu update logo:
1. Edit file `src/app/components/ViraLogo.tsx`
2. Update `public/vira-icon.svg` untuk favicon
3. Test di semua halaman yang menggunakan logo
4. Regenerate platform-specific assets jika diperlukan
