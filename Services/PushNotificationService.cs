using System.Threading.Tasks;
using FirebaseAdmin;
using FirebaseAdmin.Messaging;
using System;
using HazelnutVeb.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace HazelnutVeb.Services
{
    public class PushNotificationService
    {
        private readonly AppDbContext _context;
        private readonly ILogger<PushNotificationService> _logger;

        public PushNotificationService(AppDbContext context, ILogger<PushNotificationService> logger)
        {
            _context = context;
            _logger = logger;
        }

        public async Task SendAsync(string token, string title, string body)
        {
            if (string.IsNullOrEmpty(token)) return;

            try
            {
                if (FirebaseApp.DefaultInstance == null)
                {
                    _logger.LogDebug("Firebase is not configured; skipping push notification.");
                    return;
                }

                var message = new Message()
                {
                    Token = token,
                    Notification = new Notification()
                    {
                        Title = title,
                        Body = body
                    }
                };

                await FirebaseMessaging.DefaultInstance.SendAsync(message);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Error sending push notification");
            }
        }

        public async Task SendToAdminsAsync(string title, string body)
        {
            try
            {
                var tokens = await _context.Users
                    .AsNoTracking()
                    .Where(user => user.IsActive && user.Role == "Admin" && user.FcmToken != null && user.FcmToken != "")
                    .Select(user => user.FcmToken!)
                    .Distinct()
                    .ToListAsync();

                foreach (var token in tokens)
                {
                    await SendAsync(token, title, body);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not load admin push notification tokens");
            }
        }
    }
}
