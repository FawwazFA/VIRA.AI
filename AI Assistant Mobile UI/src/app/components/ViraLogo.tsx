import { motion } from 'motion/react';

interface ViraLogoProps {
  size?: number;
  animated?: boolean;
  className?: string;
}

export function ViraLogo({ size = 48, animated = false, className = '' }: ViraLogoProps) {
  const LogoContent = (
    <svg
      width={size}
      height={size}
      viewBox="0 0 1024 1024"
      fill="none"
      xmlns="http://www.w3.org/2000/svg"
      className={className}
    >
      {/* Background rounded square */}
      <rect
        width="1024"
        height="1024"
        rx="226"
        fill="url(#bg-gradient)"
      />
      
      {/* Orbital rings */}
      <g opacity="0.3">
        <circle
          cx="512"
          cy="512"
          r="280"
          stroke="url(#ring-gradient)"
          strokeWidth="2"
          fill="none"
          strokeDasharray="8 8"
        />
        <circle
          cx="512"
          cy="512"
          r="320"
          stroke="url(#ring-gradient)"
          strokeWidth="1.5"
          fill="none"
          strokeDasharray="6 6"
        />
      </g>

      {/* Orbital dots */}
      <circle cx="512" cy="232" r="12" fill="#B794F6" opacity="0.8" />
      <circle cx="380" cy="340" r="10" fill="#A78BFA" opacity="0.7" />
      <circle cx="644" cy="340" r="10" fill="#60A5FA" opacity="0.7" />
      <circle cx="732" cy="512" r="10" fill="#60A5FA" opacity="0.7" />
      <circle cx="644" cy="684" r="10" fill="#34D399" opacity="0.7" />
      <circle cx="380" cy="684" r="10" fill="#A78BFA" opacity="0.7" />

      {/* Main V letter with gradient */}
      <defs>
        <linearGradient id="v-gradient" x1="0%" y1="0%" x2="100%" y2="100%">
          <stop offset="0%" stopColor="#A78BFA" />
          <stop offset="50%" stopColor="#8B5CF6" />
          <stop offset="100%" stopColor="#60A5FA" />
        </linearGradient>
        
        <linearGradient id="bg-gradient" x1="0%" y1="0%" x2="100%" y2="100%">
          <stop offset="0%" stopColor="#2D3250" />
          <stop offset="100%" stopColor="#1A1F3A" />
        </linearGradient>

        <linearGradient id="ring-gradient" x1="0%" y1="0%" x2="100%" y2="100%">
          <stop offset="0%" stopColor="#8B5CF6" />
          <stop offset="100%" stopColor="#60A5FA" />
        </linearGradient>

        {/* Glow filter */}
        <filter id="glow">
          <feGaussianBlur stdDeviation="8" result="coloredBlur"/>
          <feMerge>
            <feMergeNode in="coloredBlur"/>
            <feMergeNode in="SourceGraphic"/>
          </feMerge>
        </filter>
      </defs>

      {/* V shape with glow */}
      <g filter="url(#glow)">
        <path
          d="M 340 320 L 512 680 L 684 320"
          stroke="url(#v-gradient)"
          strokeWidth="80"
          strokeLinecap="round"
          strokeLinejoin="round"
          fill="none"
        />
      </g>

      {/* Inner glow for V */}
      <path
        d="M 340 320 L 512 680 L 684 320"
        stroke="white"
        strokeWidth="40"
        strokeLinecap="round"
        strokeLinejoin="round"
        fill="none"
        opacity="0.3"
      />
    </svg>
  );

  if (animated) {
    return (
      <motion.div
        initial={{ opacity: 0, scale: 0.8 }}
        animate={{ opacity: 1, scale: 1 }}
        transition={{ duration: 0.5, ease: 'easeOut' }}
      >
        {LogoContent}
      </motion.div>
    );
  }

  return LogoContent;
}

// Simplified icon version for small sizes
export function ViraIcon({ size = 24, className = '' }: { size?: number; className?: string }) {
  return (
    <svg
      width={size}
      height={size}
      viewBox="0 0 100 100"
      fill="none"
      xmlns="http://www.w3.org/2000/svg"
      className={className}
    >
      <defs>
        <linearGradient id="icon-gradient" x1="0%" y1="0%" x2="100%" y2="100%">
          <stop offset="0%" stopColor="#A78BFA" />
          <stop offset="100%" stopColor="#60A5FA" />
        </linearGradient>
      </defs>
      <path
        d="M 25 20 L 50 80 L 75 20"
        stroke="url(#icon-gradient)"
        strokeWidth="12"
        strokeLinecap="round"
        strokeLinejoin="round"
        fill="none"
      />
    </svg>
  );
}
