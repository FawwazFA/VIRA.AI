#!/usr/bin/env python3
"""
Generate Android launcher icons for VIRA app
Creates icons in multiple resolutions from a base design
"""

from PIL import Image, ImageDraw, ImageFont
import os

def create_vira_icon(size):
    """Create VIRA icon with gradient V and orbital design"""
    # Create image with transparent background
    img = Image.new('RGBA', (size, size), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    
    # Background - rounded square with gradient effect
    # Dark navy background
    bg_color = (29, 32, 58, 255)  # #1D203A
    
    # Draw rounded rectangle background
    corner_radius = int(size * 0.22)  # 22% corner radius
    draw.rounded_rectangle(
        [(0, 0), (size, size)],
        radius=corner_radius,
        fill=bg_color
    )
    
    # Draw orbital rings (simplified)
    center = size // 2
    ring_color = (139, 92, 246, 80)  # Purple with transparency
    
    # Outer ring
    ring1_radius = int(size * 0.31)
    draw.ellipse(
        [(center - ring1_radius, center - ring1_radius),
         (center + ring1_radius, center + ring1_radius)],
        outline=ring_color,
        width=max(1, size // 256)
    )
    
    # Inner ring
    ring2_radius = int(size * 0.27)
    draw.ellipse(
        [(center - ring2_radius, center - ring2_radius),
         (center + ring2_radius, center + ring2_radius)],
        outline=ring_color,
        width=max(1, size // 256)
    )
    
    # Draw orbital dots
    dot_positions = [
        (center, int(size * 0.23)),  # Top
        (int(size * 0.37), int(size * 0.33)),  # Top-left
        (int(size * 0.63), int(size * 0.33)),  # Top-right
        (int(size * 0.72), center),  # Right
        (int(size * 0.63), int(size * 0.67)),  # Bottom-right
        (int(size * 0.37), int(size * 0.67)),  # Bottom-left
    ]
    
    dot_colors = [
        (183, 148, 246),  # Purple
        (167, 139, 250),  # Light purple
        (96, 165, 250),   # Blue
        (96, 165, 250),   # Blue
        (52, 211, 153),   # Green
        (167, 139, 250),  # Light purple
    ]
    
    dot_size = max(2, size // 85)
    for pos, color in zip(dot_positions, dot_colors):
        draw.ellipse(
            [(pos[0] - dot_size, pos[1] - dot_size),
             (pos[0] + dot_size, pos[1] + dot_size)],
            fill=color + (200,)
        )
    
    # Draw V shape (main logo)
    v_width = int(size * 0.08)  # Stroke width
    v_color_start = (167, 139, 250)  # Light purple
    v_color_end = (96, 165, 250)    # Blue
    
    # V coordinates
    v_top_left = (int(size * 0.33), int(size * 0.31))
    v_bottom = (center, int(size * 0.66))
    v_top_right = (int(size * 0.67), int(size * 0.31))
    
    # Draw V with gradient effect (simplified - use middle color)
    v_color = tuple((a + b) // 2 for a, b in zip(v_color_start, v_color_end))
    
    # Left stroke of V
    draw.line([v_top_left, v_bottom], fill=v_color + (255,), width=v_width)
    
    # Right stroke of V
    draw.line([v_bottom, v_top_right], fill=v_color + (255,), width=v_width)
    
    # Add glow effect (lighter inner line)
    glow_width = max(1, v_width // 2)
    glow_color = (255, 255, 255, 100)
    draw.line([v_top_left, v_bottom], fill=glow_color, width=glow_width)
    draw.line([v_bottom, v_top_right], fill=glow_color, width=glow_width)
    
    return img

def main():
    """Generate icons for all Android densities"""
    
    # Android icon sizes
    sizes = {
        'mipmap-mdpi': 48,
        'mipmap-hdpi': 72,
        'mipmap-xhdpi': 96,
        'mipmap-xxhdpi': 144,
        'mipmap-xxxhdpi': 192,
    }
    
    base_path = 'VIRA.Mobile/Resources'
    
    print("🎨 Generating VIRA launcher icons...")
    print()
    
    for folder, size in sizes.items():
        # Create folder if not exists
        folder_path = os.path.join(base_path, folder)
        os.makedirs(folder_path, exist_ok=True)
        
        # Generate icon
        icon = create_vira_icon(size)
        
        # Save as ic_launcher.png
        output_path = os.path.join(folder_path, 'ic_launcher.png')
        icon.save(output_path, 'PNG')
        
        print(f"✅ Created {folder}/ic_launcher.png ({size}x{size})")
    
    print()
    print("🎉 All icons generated successfully!")
    print()
    print("Icon locations:")
    for folder in sizes.keys():
        print(f"  - {base_path}/{folder}/ic_launcher.png")

if __name__ == '__main__':
    main()
