"""Render the synthetic Playwright walkthrough with Pillow and imageio-ffmpeg."""
from pathlib import Path
import subprocess, tempfile
from PIL import Image, ImageDraw, ImageFont
import imageio_ffmpeg

root = Path(__file__).resolve().parents[1]
frames = root / 'frontend/frontend-app/test-results/showcase'
steps = [
    ('PUBLIC JOBS', 'Explore an open engineering role'),
    ('CANDIDATE', 'Check the match and choose a resume'),
    ('CANDIDATE', 'Submit the application'),
    ('RECRUITER', 'Review applications for the role'),
    ('CANDIDATE', 'Track the shortlist decision'),
    ('PROJECT PLANNING', 'Describe the work, stack and deadline'),
    ('PROJECT PLANNING', 'Adjust headcount and save a revision'),
    ('RECRUITER', 'Review the private drafts created on approval'),
]

def font(size):
    return ImageFont.truetype('segoeuib.ttf', size)

with tempfile.TemporaryDirectory() as tmp:
    for index, (role, title) in enumerate(steps, 1):
        source = 9 if index == 8 else index
        screen = Image.open(frames / f'{source:02}.png').convert('RGB')
        if source in (1,3,4,5):
            screen = screen.crop((200,119,1400,831)).resize((1600,950), Image.Resampling.LANCZOS)
        canvas = Image.new('RGB', (1920,1080), '#0a1428')
        canvas.paste(screen,(160,112))
        d = ImageDraw.Draw(canvas)
        d.text((160,33),'SkillForge',font=font(38),fill='#56e3c1')
        d.text((410,34),title,font=font(36),fill='white')
        d.text((1760,25),role,font=font(21),anchor='rt',fill='#56e3c1')
        d.text((1760,60),'SYNTHETIC DEMO',font=font(17),anchor='rt',fill='#b4c7de')
        for i in range(len(steps)):
            d.rectangle((160+i*200,97,348+i*200,101),fill='#56e3c1' if i<index else '#30435d')
        canvas.save(Path(tmp)/f'{index:02}.png')
    subprocess.run([imageio_ffmpeg.get_ffmpeg_exe(),'-v','error','-y','-framerate','1/4',
        '-i',str(Path(tmp)/'%02d.png'),'-vf','fps=24','-c:v','libx264','-threads','4',
        '-preset','veryfast','-crf','16','-pix_fmt','yuv420p','-movflags','+faststart',
        str(root/'SkillForge-showcase.mp4')],check=True)
