using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Ikeya.Entities
{
    internal class Player
    {
        public Server _server = new Server();

        public Vector2 Position { get; private set; }

        public float Speed { get; set; } = 250f;

        public Player(Vector2 startingPosition)
        {
            Position = startingPosition;
        }

        public void Update(GameTime gameTime)
        {
            float deltaTime = (float)gameTime.ElapsedGameTime.TotalSeconds;
            KeyboardState keyboardState = Keyboard.GetState();

            Vector2 movement = Vector2.Zero;

            if (keyboardState.IsKeyDown(Keys.W) ||
                keyboardState.IsKeyDown(Keys.Up))
            {
                movement.Y -= 1;
            }

            if (keyboardState.IsKeyDown(Keys.S) ||
                keyboardState.IsKeyDown(Keys.Down))
            {
                movement.Y += 1;
            }

            if (keyboardState.IsKeyDown(Keys.A) ||
                keyboardState.IsKeyDown(Keys.Left))
            {
                movement.X -= 1;
            }

            if (keyboardState.IsKeyDown(Keys.D) ||
                keyboardState.IsKeyDown(Keys.Right))
            {
                movement.X += 1;
            }

            if (movement == Vector2.Zero)
                return;

            movement.Normalize();
            Position += movement * Speed * deltaTime;
        }

        public void Draw(SpriteBatch spriteBatch, Texture2D texture)
        {
            spriteBatch.Draw(
                texture,
                Position,
                null,
                Color.White,
                0f,
                Vector2.Zero,
                new Vector2(32, 32),
                SpriteEffects.None,
                0f);
        }

        public void HostGame() 
        {
            _server.Start();
            ConnectToServer();
        } 

        public void ConnectToServer(
            string host = "127.0.0.1",
            int port = 9050,
            string connectionKey = "MyGame-v1")
        {
            if (_client == null || !_client.IsRunning)
                return;

            _client.Connect(host, port, connectionKey);
        }
    }
}
